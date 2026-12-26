//! EFP compatibility checkpoint 1: test-only reference models, no runtime integration.
//! Source pins: U 37f4c08f1912fd407c70563e30290b49d00329ce;
//! F 5ef22ebd3976d40d2293524a857cdcf4de852f7d.
//! Historical reference: F managed/Services/Camera/JumpPhysics/CbmsProfile.cs
//! and managed/Services/WorldCollision/EmbeddedHostDriveTrace.Cbms.cs.
//! Only the axis tests exercise current upstream production code.
//! The other models define proposed contracts; they do not qualify live hooks,
//! native layouts, actor-id normalization, projection publication, or collision.

use cx_core::camera::drive::{key_axes, resolve_face_mode};

#[test]
fn upstream_axes_and_action_lock() {
    // face, forward, back, turn left/right, strafe left/right, walk.
    let cases = [
        (true, [1,0,0,0,0,1,0], (1,1,0)),
        (true, [1,1,0,0,0,0,0], (0,0,0)),
        (true, [0,1,0,0,0,0,1], (0,0,0)),
        (true, [1,0,0,0,0,0,1], (1,0,0)),
        (true, [0,0,1,0,0,0,0], (0,0,1)),
        (true, [0,0,0,1,0,0,0], (0,0,-1)),
        (true, [0,0,0,0,1,1,0], (0,0,0)),
        (false,[1,0,1,0,0,0,0], (1,-1,0)),
        (false,[0,0,0,1,1,0,0], (0,0,0)),
        (false,[0,0,0,0,0,0,0], (0,0,0)),
    ];
    for (face,[f,b,tl,tr,sl,sr,w], expected) in cases {
        assert_eq!(key_axes(face,f,b,tl,tr,sl,sr,w), expected);
    }
    assert!(!resolve_face_mode(true,true,false,1,0,0,0));
    assert!(!resolve_face_mode(true,true,false,0,0,1,0));
    assert!(resolve_face_mode(true,false,false,1,0,0,0));
    assert!(!resolve_face_mode(true,false,true,1,0,0,0));
}

#[derive(Clone, Copy)]
struct Profile {
    race: i32, str_: i32, dex: i32, con: i32,
    barbarian: i32, monk: i32, levels: i32,
}

impl Profile {
    fn valid(self) -> bool {
        (0..=6).contains(&self.race)
            && [self.str_,self.dex,self.con].iter().all(|v| (1..=100).contains(v))
            && (1..=255).contains(&self.levels)
            && self.barbarian >= 0 && self.monk >= 0
            && i64::from(self.barbarian) + i64::from(self.monk) <= i64::from(self.levels)
    }
    fn ability(v: i32) -> f32 { ((v - 10) as f32 * 0.5).floor() }
    fn race_scale(self) -> f32 { if matches!(self.race,0|2|3) { 2.0/3.0 } else { 1.0 } }
    fn ground(self, run: bool) -> f32 {
        if !self.valid() { return 1.0; }
        let (s,d,c) = (Self::ability(self.str_),Self::ability(self.dex),Self::ability(self.con));
        let factor = if run { 1.0+0.035*s+0.025*d+0.015*c } else { 1.0+0.025*d+0.01*c };
        self.race_scale() * factor.clamp(0.8,1.2)
    }
    fn rate(self, native: f32, run: bool) -> f32 {
        if native.is_finite() && native > 0.0 && native <= 50000.0 {
            native * self.ground(run)
        } else { native }
    }
    fn impulse(self) -> f32 {
        if !self.valid() { return 5.0; }
        let training = (if self.barbarian > 0 {0.04_f32} else {0.0})
            .max((self.monk as f32 * 0.008).min(0.12));
        let factor = 1.0+0.025*Self::ability(self.str_)+0.015*Self::ability(self.dex)
            +0.01*Self::ability(self.con)+training;
        5.0 * self.race_scale().sqrt() * factor.clamp(0.8,1.2)
    }
    fn rise(self) -> f32 { let r = self.impulse()/5.0; 1.15*r*r }
}
const BASE: Profile = Profile {race:6,str_:10,dex:10,con:10,barbarian:0,monk:0,levels:1};
fn near(actual: f32, expected: f32) {
    assert!((actual-expected).abs() < 0.0001, "actual {actual}, expected {expected}");
}

#[test]
fn cbms_reference_vectors() {
    near(BASE.ground(false),1.0);
    near(BASE.ground(true),1.0);
    near(BASE.impulse(),5.0);
    near(BASE.rise(),1.15);
    for race in [0,2,3] {
        let p = Profile {race,..BASE};
        near(p.ground(false),0.6666667);
        near(p.ground(true),0.6666667);
        near(p.impulse(),4.082483);
        near(p.rise(),0.7666667);
    }
    let monk = Profile {str_:16,dex:14,con:12,monk:5,levels:5,..BASE};
    near(monk.ground(false),1.06);
    near(monk.ground(true),1.17);
    near(monk.impulse(),5.775);
    near(monk.rate(6.0,true),7.02); // already-adjusted native rate, multiply once
    near(Profile {dex:9,..BASE}.ground(false),0.975);
    let weak = Profile {str_:1,dex:1,con:1,..BASE};
    near(weak.ground(true),0.8);
    near(weak.impulse(),4.0);
    let strong = Profile {str_:100,dex:100,con:100,..BASE};
    near(strong.ground(false),1.2);
    near(strong.impulse(),6.0);
    near(Profile {barbarian:1,monk:5,levels:6,..BASE}.impulse(),5.2);
    near(Profile {monk:20,levels:20,..BASE}.impulse(),5.6);
}

#[test]
fn cbms_invalid_and_native_rate_passthrough() {
    for p in [Profile {race:7,..BASE}, Profile {dex:0,..BASE},
              Profile {levels:0,..BASE}, Profile {barbarian:2,..BASE},
              Profile {monk:i32::MAX,barbarian:i32::MAX,..BASE}] {
        assert!(!p.valid());
        near(p.rate(4.0,true),4.0);
        near(p.impulse(),5.0);
    }
    let p = Profile {race:0,..BASE};
    for native in [0.0,-1.0,50001.0,f32::INFINITY] {
        assert_eq!(p.rate(native,true),native);
    }
    assert!(p.rate(f32::NAN,true).is_nan());
}

fn vertical_fov(horizontal_deg: f64, aspect: f64) -> Option<f64> {
    if !horizontal_deg.is_finite() || horizontal_deg <= 0.0 || horizontal_deg >= 180.0
        || !aspect.is_finite() || aspect <= 0.0 { return None; }
    let v = 2.0 * ((horizontal_deg.to_radians()*0.5).tan()/aspect).atan();
    Some(v.to_degrees())
}

#[test]
fn lens_reference_vectors() {
    for (h,a,expected) in [(90.0,16.0/9.0,58.715507),(90.0,4.0/3.0,73.739795),
                            (90.0,1.0,90.0)] {
        assert!((vertical_fov(h,a).unwrap()-expected).abs()<0.0001);
    }
    for (h,a) in [(0.0,1.0),(180.0,1.0),(90.0,0.0),(f64::NAN,1.0),(90.0,f64::INFINITY)] {
        assert!(vertical_fov(h,a).is_none());
    }
}

#[derive(Clone, Copy, PartialEq, Eq)]
struct Owner { actor: u32, area: u32, epoch: i64 }

// Identity inputs are already normalized; this is not a native owner resolver.
fn sample_usable(ready: bool, single_player: bool, sample: Owner, current: Owner,
                 captured_ms: i64, now_ms: i64) -> bool {
    ready && single_player && sample == current && current.actor != 0
        && current.area != 0 && current.epoch > 0
        && now_ms.checked_sub(captured_ms).is_some_and(|age| (0..2000).contains(&age))
}

#[test]
fn lifetime_scope_and_age_contract() {
    let owner = Owner {actor:1,area:2,epoch:3};
    assert!(sample_usable(true,true,owner,owner,100,2099));
    assert!(!sample_usable(true,true,owner,owner,100,2100));
    assert!(!sample_usable(true,true,owner,owner,100,99));
    for next in [Owner {actor:2,..owner},Owner {area:3,..owner},Owner {epoch:4,..owner}] {
        assert!(!sample_usable(true,true,owner,next,100,100));
    }
    assert!(!sample_usable(false,true,owner,owner,100,100));
    assert!(!sample_usable(true,false,owner,owner,100,100));
    assert!(!sample_usable(true,true,owner,owner,i64::MIN,i64::MAX));
}
