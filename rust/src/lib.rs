//! Optional, one-shot service controls for an authenticated Second Seat session.
//! The caller verifies the WTS parent/child relationship, account SID and boot,
//! and journals the plan before requesting a change. Never accept service names
//! or PIDs from the settings file.

#[cfg(windows)]
use std::panic::catch_unwind;

#[cfg(windows)]
mod windows;
#[cfg(test)]
mod tests;

const SERVICES: [(u32, &str); 4] = [
    (1, "CaptureService"),
    (2, "BcastDVRUserService"),
    (4, "CDPUserSvc"),
    (8, "OneSyncSvc"),
];

#[derive(Clone, Copy, PartialEq, Eq)]
enum Action {
    Plan,
    Pause,
    Resume,
}

#[derive(Clone, PartialEq, Eq)]
struct User {
    session: u32,
    logon: u64,
    sid: Vec<u8>,
    logon_sid: Option<Vec<u8>>,
}

impl User {
    fn owns(&self, process: &Self) -> bool {
        self.session == process.session
            && self.sid == process.sid
            && (self.logon == process.logon
                || (self.logon_sid.is_some() && self.logon_sid == process.logon_sid))
    }
}

fn valid_sessions(owner: u32, child: u32, console: u32) -> bool {
    !matches!(owner, 0 | u32::MAX)
        && !matches!(child, 0 | u32::MAX)
        && owner == console
        && child != owner
}

fn valid_users(owner: &User, child: &User) -> bool {
    owner.session != child.session
        && owner.logon != 0
        && child.logon != 0
        && child.logon != owner.logon
        && !owner.sid.is_empty()
        && !child.sid.is_empty()
        && owner.sid != child.sid
}

#[derive(Clone, Copy, PartialEq, Eq)]
struct Status {
    kind: u32,
    state: u32,
    accepts: u32,
    pid: u32,
}

impl Status {
    fn instance(self) -> bool {
        matches!(self.kind, 0xd0 | 0xe0 | 0xf0)
    }

    fn eligible(self, action: Action) -> bool {
        // SERVICE_USER_SERVICE | SERVICE_USERSERVICE_INSTANCE with the Win32
        // process bits (including split svchost instances). A template lacks 0x80.
        self.instance()
            && match action {
                Action::Resume => (self.state == 1 && self.pid == 0)
                    || (self.state == 4 && self.pid != 0),
                _ => self.state == 4 && self.pid != 0 && self.accepts & 1 != 0,
            }
    }
}

// One opened SCM object from validation through dispatch. Keep the process
// handle alive too, so another process cannot reuse the PID during the checks.
trait Instance {
    type Process;
    fn status(&self) -> Option<Status>;
    fn no_dependents(&self) -> bool;
    fn host(&self, pid: u32) -> Option<(Self::Process, User)>;
    fn same_logon(&self, expected: &User) -> bool;
    fn change(&self, action: Action) -> bool;
}

fn apply(
    service: &impl Instance,
    action: Action,
    target: &User,
) -> Option<()> {
    let status = service.status()?;
    if !status.eligible(action) || !service.no_dependents() {
        return None;
    }
    let _hold = if status.pid == 0 {
        None // No process exists. The caller journalled both logon and instance suffix.
    } else {
        let (handle, actual) = service.host(status.pid)?;
        if !target.owns(&actual) {
            return None;
        }
        Some(handle)
    };
    if !service.same_logon(target) || service.status()? != status {
        return None;
    }
    // Windows may trigger-start an instance before the user asks to restore.
    // Clear that bit only after revalidating the running host and logon.
    if action == Action::Plan || (action == Action::Resume && status.state == 4) {
        return Some(());
    }
    service.change(action).then_some(())
}

// The SCM instance suffix need not equal TOKEN_STATISTICS.AuthenticationId.
// Discover it only through a running service host with a verified child token.
fn split_name(name: &str) -> Option<(&str, u64)> {
    let (base, suffix) = name.rsplit_once('_')?;
    if base.is_empty() || suffix.len() > 16 || suffix.starts_with('0') || !suffix.bytes().all(|c| c.is_ascii_hexdigit()) {
        return None;
    }
    Some((base, u64::from_str_radix(suffix, 16).ok()?))
}

fn parse_name(name: &str) -> Option<(u32, u64)> {
    let (base, suffix) = split_name(name)?;
    let bit = SERVICES.iter().find(|(_, key)| base.eq_ignore_ascii_case(key))?.0;
    Some((bit, suffix))
}

fn discover<'a>(instances: impl Iterator<Item = (&'a str, Status)>, mut verified: impl FnMut(u32) -> bool) -> Option<u64> {
    let mut found = None;
    for (name, state) in instances {
        let Some((_, suffix)) = parse_name(name) else { continue; };
        if !state.eligible(Action::Plan) || !verified(state.pid) { continue; }
        if found.is_some_and(|id| id != suffix) { return None; }
        found = Some(suffix);
    }
    found
}

// Stopped instances have no process token. Cross-check their journalled
// suffix against a surviving, running per-user peer in this exact logon.
// Peer names are discovery data only and never passed to OpenService.
fn owns_suffix(peers: &[(u64, u32)], suffix: u64, mut verified: impl FnMut(u32) -> bool) -> bool {
    suffix != 0 && peers.iter().any(|&(id, pid)| id == suffix && verified(pid))
}

fn visit<S: Instance>(
    action: Action,
    target: &User,
    expected: u64,
    suffix: u64,
    mask: u32,
    mut open: impl FnMut(&str) -> Option<S>,
) -> u32 {
    if expected == 0 || target.logon != expected || suffix == 0 {
        return 0;
    }
    let mut result = 0;
    for (bit, base) in SERVICES {
        if mask & bit == 0 {
            continue;
        }
        let name = format!("{base}_{suffix:x}");
        if let Some(service) = open(&name) {
            if apply(&service, action, target).is_some() {
                result |= bit;
            }
        }
    }
    result
}

#[cfg(windows)]
fn run(owner: u32, child: u32, mask: u32, action: Action, logon: u64, suffix: u64) -> u32 {
    if mask & 0x0f == 0 {
        return 0;
    }
    let Some(target) = windows::target(owner, child, action == Action::Resume) else {
        return 0;
    };
    let Some(scm) = windows::Manager::open() else {
        return 0;
    };
    let (logon, suffix) = match action {
        Action::Plan => (target.logon, scm.suffix(&target).unwrap_or(0)),
        Action::Pause if scm.suffix(&target) != Some(suffix) => return 0,
        Action::Resume if !scm.owns(&target, suffix) => return 0,
        _ => (logon, suffix),
    };
    visit(action, &target, logon, suffix, mask, |name| {
        scm.service(name, action, owner)
    })
}

#[cfg(windows)]
#[no_mangle]
pub extern "C" fn LabChildLogon(owner: u32, child: u32) -> u64 {
    catch_unwind(|| windows::target(owner, child, true).map_or(0, |u| u.logon)).unwrap_or(0)
}

#[cfg(windows)]
#[no_mangle]
pub extern "C" fn LabInstanceSuffix(owner: u32, child: u32, logon: u64) -> u64 {
    catch_unwind(|| {
        let target = windows::target(owner, child, false)?;
        if logon != target.logon { return None; }
        windows::Manager::open()?.suffix(&target)
    }).ok().flatten().unwrap_or(0)
}

#[cfg(windows)]
#[no_mangle]
pub extern "C" fn LabPlanServices(owner: u32, child: u32, mask: u32) -> u32 {
    catch_unwind(|| run(owner, child, mask, Action::Plan, 0, 0)).unwrap_or(0)
}

#[cfg(windows)]
#[no_mangle]
pub extern "C" fn LabPauseLogon(owner: u32, child: u32, mask: u32, logon: u64, suffix: u64) -> u32 {
    catch_unwind(|| run(owner, child, mask, Action::Pause, logon, suffix)).unwrap_or(0)
}

#[cfg(windows)]
#[no_mangle]
pub extern "C" fn LabResumeLogon(owner: u32, child: u32, mask: u32, logon: u64, suffix: u64) -> u32 {
    catch_unwind(|| run(owner, child, mask, Action::Resume, logon, suffix)).unwrap_or(0)
}
