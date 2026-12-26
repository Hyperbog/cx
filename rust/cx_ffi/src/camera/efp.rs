//! Registration diagnostics only. No native memory, frame callback or gameplay hook.

use cx_core::efp::registration;

#[unsafe(no_mangle)]
pub extern "C" fn cxrs_efp_registration(requested: u8) -> u8 {
    registration(requested != 0, cfg!(all(target_os = "windows", target_arch = "x86_64"))) as u8
}

#[cfg(test)]
mod tests {
    use super::*;

    #[test]
    fn efp_registration_ffi_never_grants_authority() {
        assert_eq!(cxrs_efp_registration(0), 0);
        let expected = if cfg!(all(target_os = "windows", target_arch = "x86_64")) { 2 } else { 1 };
        for requested in 1..=u8::MAX {
            assert_eq!(cxrs_efp_registration(requested), expected);
        }
    }
}
