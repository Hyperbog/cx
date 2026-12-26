//! EFP pure compatibility foundation. No gameplay callers, hooks or engine memory.
//! Historical math: Hyperbog/cx@5ef22ebd, Camera/JumpPhysics/CbmsProfile.cs.
//! Eligibility inputs are witnesses supplied by a future adapter, not native verification.
//! This module grants no authority to publish a camera or submit a game action.

use crate::math::{atan2_f32, sqrt_f32, tan_f32};

// This is registration readiness, not the per-frame Scope below.
// Checkpoint 2.0 has no Ready variant: a preference is never authority.
// The next runtime checkpoint must explicitly qualify and extend this contract.
#[repr(u8)]
#[derive(Clone, Copy, Debug, PartialEq, Eq)]
pub enum Registration {
    Off = 0,
    UnsupportedPlatform = 1,
    NativeUnqualified = 2,
}

pub const fn registration(requested: bool, windows_x64: bool) -> Registration {
    if !requested {
        Registration::Off
    } else if !windows_x64 {
        Registration::UnsupportedPlatform
    } else {
        Registration::NativeUnqualified
    }
}


#[derive(Clone, Copy, Debug, PartialEq, Eq)]
pub struct Profile {
    pub race: i32,
    pub str_: i32,
    pub dex: i32,
    pub con: i32,
    pub barbarian: i32,
    pub monk: i32,
    pub levels: i32,
}

impl Profile {
    pub fn valid(self) -> bool {
        (0..=6).contains(&self.race)
            && [self.str_, self.dex, self.con].iter().all(|v| (1..=100).contains(v))
            && (1..=255).contains(&self.levels)
            && self.barbarian >= 0 && self.monk >= 0
            && i64::from(self.barbarian) + i64::from(self.monk) <= i64::from(self.levels)
    }

    // Integer floor, including odd scores below ten. Called only after validation.
    fn ability(v: i32) -> f32 { (v - 10).div_euclid(2) as f32 }

    fn race_scale(self) -> f32 {
        if matches!(self.race, 0 | 2 | 3) { 2.0 / 3.0 } else { 1.0 }
    }

    pub fn ground(self, run: bool) -> f32 {
        if !self.valid() { return 1.0; }
        let (s, d, c) = (Self::ability(self.str_), Self::ability(self.dex), Self::ability(self.con));
        let factor = if run { 1.0 + 0.035*s + 0.025*d + 0.015*c } else { 1.0 + 0.025*d + 0.01*c };
        self.race_scale() * factor.clamp(0.8, 1.2)
    }

    /// Pure historical calculation. Call once on the original native rate.
    pub fn rate(self, native: f32, run: bool) -> f32 {
        if self.valid() && native.is_finite() && native > 0.0 && native <= 50000.0 {
            native * self.ground(run)
        } else { native }
    }

    pub fn impulse(self) -> f32 {
        if !self.valid() { return 5.0; }
        let training = (if self.barbarian > 0 { 0.04_f32 } else { 0.0 })
            .max((self.monk as f32 * 0.008).min(0.12));
        let factor = 1.0 + 0.025*Self::ability(self.str_) + 0.015*Self::ability(self.dex)
            + 0.01*Self::ability(self.con) + training;
        5.0 * sqrt_f32(self.race_scale()) * factor.clamp(0.8, 1.2)
    }

    pub fn rise(self) -> f32 {
        let r = self.impulse() / 5.0;
        1.15 * r * r
    }
}

/// Symmetric perspective lens, in degrees. Does not inspect or publish a matrix.
/// Degenerate values, including those rounded out of range, are refused.
pub fn vertical_fov(horizontal_deg: f32, aspect: f32) -> Option<f32> {
    if !horizontal_deg.is_finite() || horizontal_deg <= 0.0 || horizontal_deg >= 180.0
        || !aspect.is_finite() || aspect <= 0.0 { return None; }
    let half = horizontal_deg * (core::f32::consts::PI / 360.0);
    let slope = tan_f32(half);
    if !slope.is_finite() || slope <= 0.0 { return None; }
    let v = 2.0 * atan2_f32(slope, aspect) * (180.0 / core::f32::consts::PI);
    (v.is_finite() && v > 0.0 && v < 180.0).then_some(v)
}

/// Already-normalized identities; no pointers or native object-ID translation.
#[derive(Clone, Copy, Debug, Default, PartialEq, Eq)]
pub struct Owner { pub actor: u32, pub area: u32, pub epoch: i64 }

pub fn sample_usable(ready: bool, single_player: bool, sample: Owner, current: Owner,
                     captured_ms: i64, now_ms: i64) -> bool {
    ready && single_player && sample == current && current.actor != 0
        && current.area != 0 && current.epoch > 0
        && now_ms.checked_sub(captured_ms).is_some_and(|age| (0..2000).contains(&age))
}

/// All positive eligibility witnesses default to false. Build verification means
/// Windows x64 8193.37-17 AND validated native symbols, not a version label alone.
#[derive(Clone, Copy, Debug, Default, PartialEq, Eq)]
pub struct Scope {
    pub opted_in: bool,
    pub build_verified: bool,
    pub local_single_player: bool,
    pub policy_allows: bool,
    pub driving_mode: bool,
    pub upstream_action_active: bool,
    pub world_input_owned: bool,
    pub identity_verified: bool,
}

impl Scope {
    pub fn eligible(self) -> bool {
        self.opted_in && self.build_verified && self.local_single_player
            && self.policy_allows && self.driving_mode && self.upstream_action_active
            && self.world_input_owned && self.identity_verified
    }
}

/// Observed CBMS data only. Invalid scope, clock, owner or age clears the sample,
/// so an observed loss of eligibility cannot revive retained data.
#[derive(Default)]
pub struct ProfileCache { sample: Option<(Owner, i64, Profile)> }

impl ProfileCache {
    pub fn clear(&mut self) { self.sample = None; }

    pub fn observe(&mut self, scope: Scope, owner: Owner, now_ms: i64, profile: Profile) {
        self.sample = if scope.eligible() && profile.valid()
            && sample_usable(true, true, owner, owner, now_ms, now_ms) {
            Some((owner, now_ms, profile))
        } else { None };
    }

    pub fn current(&mut self, scope: Scope, owner: Owner, now_ms: i64) -> Option<Profile> {
        if let Some((sample, captured, profile)) = self.sample {
            if scope.eligible() && sample_usable(true, true, sample, owner, captured, now_ms) {
                return Some(profile);
            }
        }
        self.clear();
        None
    }

    /// Pass through the original value bit-for-bit if no eligible profile exists.
    /// Does not call any native getter or send a movement command.
    pub fn rate(&mut self, scope: Scope, owner: Owner, now_ms: i64, native: f32, run: bool) -> f32 {
        self.current(scope, owner, now_ms).map_or(native, |p| p.rate(native, run))
    }

    /// No EFP jump proposal if eligibility or profile is absent.
    pub fn jump(&mut self, scope: Scope, owner: Owner, now_ms: i64) -> Option<(f32, f32)> {
        self.current(scope, owner, now_ms).map(|p| (p.impulse(), p.rise()))
    }
}
