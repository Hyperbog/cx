//! Checkpoint 1.2: fixed independent vectors exercise the pure EFP core.
//! Source pins: upstream 37f4c08f; historical fork 5ef22ebd.
//! No engine access: these tests do not qualify native layout or runtime ownership.

use cx_core::camera::drive::{key_axes, resolve_face_mode};
use cx_core::efp::{Owner, Profile, ProfileCache, Scope, sample_usable, vertical_fov};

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

#[test]
fn lens_reference_vectors() {
    for (h,a,expected) in [(90.0,16.0/9.0,58.715507),(90.0,4.0/3.0,73.739795),
                            (90.0,1.0,90.0)] {
        assert!((vertical_fov(h,a).unwrap()-expected).abs()<0.0001);
    }
    for (h,a) in [(0.0,1.0),(180.0,1.0),(90.0,0.0),(f32::NAN,1.0),(90.0,f32::INFINITY)] {
        assert!(vertical_fov(h,a).is_none());
    }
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

const READY: Scope = Scope {
    opted_in: true, build_verified: true, local_single_player: true,
    policy_allows: true, driving_mode: true, upstream_action_active: true,
    world_input_owned: true, identity_verified: true,
};
const OWNER: Owner = Owner { actor: 1, area: 2, epoch: 3 };

#[test]
fn disabled_scope_passthrough_and_no_jump() {
    let denied = [
        Scope::default(), Scope { opted_in:false,..READY },
        Scope { build_verified:false,..READY }, Scope { local_single_player:false,..READY },
        Scope { policy_allows:false,..READY }, Scope { driving_mode:false,..READY },
        Scope { upstream_action_active:false,..READY }, Scope { world_input_owned:false,..READY },
        Scope { identity_verified:false,..READY },
    ];
    assert!(READY.eligible());
    for scope in denied {
        assert!(!scope.eligible());
        let mut cache = ProfileCache::default();
        for bits in [4.0_f32.to_bits(), 0x80000000, 0x7fc01234, f32::INFINITY.to_bits()] {
            cache.observe(READY, OWNER, 100, Profile {race:0,..BASE});
            assert_eq!(cache.rate(scope, OWNER, 101, f32::from_bits(bits), true).to_bits(), bits);
            assert!(cache.jump(READY, OWNER, 101).is_none(), "old sample must not revive");
        }
        cache.observe(scope, OWNER, 100, BASE);
        assert!(cache.jump(READY, OWNER, 101).is_none());
    }
}

#[test]
fn cache_identity_and_expiry_invalidate() {
    let mut cache = ProfileCache::default();
    let p = Profile { race:0,..BASE };
    cache.observe(READY, OWNER, 100, p);
    near(cache.rate(READY, OWNER, 101, 6.0, true), 4.0);
    near(cache.jump(READY, OWNER, 2099).unwrap().0, 4.082483);
    for (owner, now) in [(OWNER,2100),(OWNER,99),(Owner {actor:2,..OWNER},101),
                         (Owner {area:3,..OWNER},101),(Owner {epoch:4,..OWNER},101)] {
        cache.observe(READY, OWNER, 100, p);
        assert!(cache.current(READY, owner, now).is_none());
        assert!(cache.current(READY, OWNER, 101).is_none());
    }
    cache.observe(READY, OWNER, 100, p);
    cache.observe(READY, OWNER, 101, Profile {race:-1,..BASE});
    assert!(cache.current(READY, OWNER, 102).is_none());
    cache.observe(READY, Owner::default(), 100, p);
    assert!(cache.current(READY, Owner::default(), 101).is_none());
    cache.observe(READY, OWNER, 100, p);
    cache.clear();
    assert!(cache.current(READY, OWNER, 101).is_none());
}

#[test]
fn registration_never_arms_gameplay() {
    use cx_core::efp::{Registration, registration};
    assert_eq!(registration(false, false), Registration::Off);
    assert_eq!(registration(false, true), Registration::Off);
    assert_eq!(registration(true, false), Registration::UnsupportedPlatform);
    assert_eq!(registration(true, true), Registration::NativeUnqualified);
    // Stable FFI values; none is a grant of runtime authority.
    assert_eq!(Registration::Off as u8, 0);
    assert_eq!(Registration::UnsupportedPlatform as u8, 1);
    assert_eq!(Registration::NativeUnqualified as u8, 2);
}
