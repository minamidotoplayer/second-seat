//! Windows x64 only. Keep the DLL dependency-free. The SCM and kernel use
//! different close functions. Neither access path can configure a service,
//! terminate a process or write to the registry.

use super::{ discover, valid_sessions, valid_users, Action, Instance, Status, User };
use std::ffi::c_void;
use std::mem::size_of;
use std::ptr::{ null, null_mut };
use std::time::{ Duration, Instant };

#[cfg(not(target_pointer_width = "64"))]
compile_error!("Second Seat Lab requires Windows x64");

type Raw = *mut c_void;
type Bool = i32;

#[repr(C)]
#[derive(Default, Clone, Copy)]
struct ServiceStatus {
    kind: u32,
    state: u32,
    accepted: u32,
    exit: u32,
    extra: u32,
    checkpoint: u32,
    wait: u32,
    pid: u32,
    flags: u32,
}

impl ServiceStatus {
    fn status(self) -> Status {
        Status {
            kind: if self.flags == 0 { self.kind } else { 0 },
            state: self.state,
            accepts: self.accepted,
            pid: self.pid,
        }
    }
}

#[repr(C)]
struct Entry {
    name: *const u16,
    display: *const u16,
    status: ServiceStatus,
}

#[link(name = "kernel32")]
unsafe extern "system" {
    fn WTSGetActiveConsoleSessionId() -> u32;
    fn OpenProcess(access: u32, inherit: Bool, pid: u32) -> Raw;
    fn CloseHandle(handle: Raw) -> Bool;
}
#[link(name = "wtsapi32")]
unsafe extern "system" {
    fn WTSQueryUserToken(session: u32, token: *mut Raw) -> Bool;
    fn WTSQuerySessionInformationW(server: Raw, session: u32, class: u32, data: *mut Raw, bytes: *mut u32) -> Bool;
    fn WTSFreeMemory(buffer: Raw);
}
#[link(name = "advapi32")]
unsafe extern "system" {
    fn OpenProcessToken(process: Raw, access: u32, token: *mut Raw) -> Bool;
    fn GetTokenInformation(token: Raw, class: u32, data: Raw, capacity: u32, used: *mut u32) -> Bool;
    fn OpenSCManagerW(machine: *const u16, database: *const u16, access: u32) -> Raw;
    fn OpenServiceW(manager: Raw, name: *const u16, access: u32) -> Raw;
    fn CloseServiceHandle(handle: Raw) -> Bool;
    fn EnumServicesStatusExW(manager: Raw, info: u32, types: u32, states: u32, data: Raw, capacity: u32,
        needed: *mut u32, returned: *mut u32, resume: *mut u32, group: *const u16) -> Bool;
    fn QueryServiceStatusEx(service: Raw, info: u32, data: *mut ServiceStatus, capacity: u32, used: *mut u32) -> Bool;
    fn EnumDependentServicesW(service: Raw, state: u32, data: Raw, capacity: u32, needed: *mut u32, returned: *mut u32) -> Bool;
    fn ControlService(service: Raw, control: u32, status: *mut [u32; 7]) -> Bool;
    fn StartServiceW(service: Raw, count: u32, argv: *const *const u16) -> Bool;
}

pub(super) struct Handle(Raw);
impl Drop for Handle {
    fn drop(&mut self) { unsafe { CloseHandle(self.0); } }
}
struct ScHandle(Raw);
impl Drop for ScHandle {
    fn drop(&mut self) { unsafe { CloseServiceHandle(self.0); } }
}
impl ScHandle {
    fn new(raw: Raw) -> Option<Self> { (!raw.is_null()).then(|| Self(raw)) }
}

// Fixed-size stack storage covers TOKEN_STATISTICS, TOKEN_USER and the single
// TOKEN_GROUPS element returned by TokenLogonSid. Extract pointers before moving
// this buffer. Copy only an in-bounds binary SID, never a token handle.
#[repr(align(8))]
struct TokenData([u8; 128]);
impl TokenData {
    fn read(&mut self, token: &Handle, class: u32) -> Option<&[u8]> {
        let mut bytes = 0;
        if unsafe { GetTokenInformation(token.0, class, self.0.as_mut_ptr().cast(), self.0.len() as u32, &mut bytes) } == 0 {
            return None;
        }
        self.0.get(..bytes as usize)
    }
}
fn sid(data: &[u8], offset: usize) -> Option<Vec<u8>> {
    let addr = usize::from_ne_bytes(data.get(offset..offset + 8)?.try_into().ok()?);
    let at = addr.checked_sub(data.as_ptr() as usize)?;
    let bytes = data.get(at..)?;
    // SID_REVISION, SubAuthorityCount, identifier authority[6], subauthorities.
    if bytes.len() < 8 || bytes[0] != 1 || !(1..=15).contains(&bytes[1]) { return None; }
    Some(bytes.get(..8 + 4 * bytes[1] as usize)?.to_vec())
}
fn identity(token: Handle) -> Option<User> {
    let mut buffer = TokenData([0; 128]);
    let session = u32::from_ne_bytes(buffer.read(&token, 12)?.try_into().ok()?); // TokenSessionId
    let stats = buffer.read(&token, 10)?; // TokenStatistics, AuthenticationId follows TokenId
    let logon = u64::from_ne_bytes(stats.get(8..16)?.try_into().ok()?);
    if logon == 0 { return None; }
    let user = sid(buffer.read(&token, 1)?, 0)?;
    let logon_sid = buffer.read(&token, 28).and_then(|b| {
        if b.get(..4)? != 1u32.to_ne_bytes() { return None; }
        let value = sid(b, 8)?;
        // SECURITY_LOGON_IDS_RID, S-1-5-5-X-Y.
        value.starts_with(&[1, 3, 0, 0, 0, 0, 0, 5, 5, 0, 0, 0]).then_some(value)
    });
    Some(User { session, logon, sid: user, logon_sid })
}
fn session_user(session: u32) -> Option<User> {
    let mut raw = null_mut();
    if unsafe { WTSQueryUserToken(session, &mut raw) } == 0 || raw.is_null() { return None; }
    identity(Handle(raw)).filter(|user| user.session == session)
}
fn connection_state(session: u32) -> Option<u32> {
    let mut data = null_mut();
    let mut len = 0;
    unsafe {
        if WTSQuerySessionInformationW(null_mut(), session, 8, &mut data, &mut len) == 0 || data.is_null() {
            return None;
        }
        let state = (len >= 4).then(|| data.cast::<u32>().read_unaligned());
        WTSFreeMemory(data);
        state
    }
}
pub(super) fn target(owner: u32, child: u32, allow_disconnected: bool) -> Option<User> {
    if !valid_sessions(owner, child, unsafe { WTSGetActiveConsoleSessionId() }) { return None; }
    match connection_state(child)? {
        0 => (), // WTSActive
        4 if allow_disconnected => (), // WTSDisconnected
        _ => return None,
    }
    let primary = session_user(owner)?;
    let secondary = session_user(child)?;
    valid_users(&primary, &secondary).then_some(secondary)
}
fn host(pid: u32) -> Option<(Handle, User)> {
    let process = unsafe { OpenProcess(0x1000, 0, pid) }; // PROCESS_QUERY_LIMITED_INFORMATION
    if process.is_null() { return None; }
    let process = Handle(process);
    let mut raw = null_mut();
    if unsafe { OpenProcessToken(process.0, 8, &mut raw) } == 0 || raw.is_null() { return None; } // TOKEN_QUERY
    Some((process, identity(Handle(raw))?))
}

pub(super) struct Manager {
    scm: ScHandle,
    // Snapshot of active service hosts. Retain the names of candidates only.
    names: Vec<(String, Status)>,
    pids: Vec<u32>,
    peers: Vec<(u64, u32)>,
}

impl Manager {
    pub(super) fn open() -> Option<Self> {
        let scm = ScHandle::new(unsafe { OpenSCManagerW(null(), null(), 1 | 4) })?; // connect, enumerate
        // SCM returns rows and UTF-16 strings together. Fail closed if its 256 KiB
        // maximum page is incomplete: an unseen second service could share a PID.
        const CAPACITY: usize = 256 * 1024;
        let mut storage = vec![0u64; CAPACITY / 8];
        let raw = storage.as_mut_ptr();
        let (mut needed, mut count) = (0, 0);
        if unsafe { EnumServicesStatusExW(scm.0, 0, 0x30, 1, raw.cast(), CAPACITY as u32, &mut needed, &mut count, null_mut(), null()) } == 0
            || count as usize > CAPACITY / size_of::<Entry>() { return None; }
        let rows = unsafe { std::slice::from_raw_parts(raw.cast::<Entry>(), count as usize) };
        let strings = unsafe { std::slice::from_raw_parts(raw.cast::<u16>(), CAPACITY / 2) };
        let mut names = Vec::new();
        let mut pids = Vec::with_capacity(rows.len());
        let mut peers = Vec::new();
        for row in rows {
            let status = row.status.status();
            if status.pid == 0 { continue; }
            pids.push(status.pid);
            if !status.instance() || status.state != 4 { continue; }
            let at = (row.name as usize).checked_sub(raw as usize)?;
            if at % 2 != 0 || at < rows.len() * size_of::<Entry>() { return None; }
            let tail = strings.get(at / 2..)?;
            let len = tail.iter().position(|&x| x == 0)?;
            if let Ok(name) = String::from_utf16(&tail[..len]) {
                if let Some((_, suffix)) = super::split_name(&name) { peers.push((suffix, status.pid)); }
                if super::parse_name(&name).is_some() { names.push((name, status)); }
            }
        }
        Some(Self { scm, names, pids, peers })
    }
    fn single(&self, pid: u32) -> bool {
        self.pids.iter().filter(|&&id| id == pid).count() == 1
    }
    pub(super) fn suffix(&self, user: &User) -> Option<u64> {
        discover(self.names.iter().map(|(name, state)| (name.as_str(), *state)), |pid| {
            self.single(pid) && host(pid).is_some_and(|(_, actual)| user.owns(&actual))
        })
    }
    pub(super) fn owns(&self, user: &User, suffix: u64) -> bool {
        super::owns_suffix(&self.peers, suffix, |pid| host(pid).is_some_and(|(_, actual)| user.owns(&actual)))
    }
    pub(super) fn service(&self, name: &str, action: Action, owner: u32) -> Option<Service<'_>> {
        let wide: Vec<_> = name.encode_utf16().chain([0]).collect();
        // Always query status and dependents. Pause requires both STOP and
        // START so the caller can undo a stop. A plan requests neither.
        let access = 4 | 8 | match action { Action::Plan => 0, Action::Pause => 0x30, Action::Resume => 0x10 };
        let handle = ScHandle::new(unsafe { OpenServiceW(self.scm.0, wide.as_ptr(), access) })?;
        Some(Service { manager: self, handle, owner, action })
    }
}

pub(super) struct Service<'a> {
    manager: &'a Manager,
    handle: ScHandle,
    owner: u32,
    action: Action,
}
impl Instance for Service<'_> {
    type Process = Handle;
    fn status(&self) -> Option<Status> {
        let mut value = ServiceStatus::default();
        let mut used = 0;
        let ok = unsafe { QueryServiceStatusEx(self.handle.0, 0, &mut value, size_of::<ServiceStatus>() as u32, &mut used) };
        (ok != 0).then(||value.status())
    }
    fn no_dependents(&self) -> bool {
        let (mut needed, mut count) = (0, 0);
        let ok = unsafe { EnumDependentServicesW(self.handle.0, 3, null_mut(), 0, &mut needed, &mut count) };
        ok != 0 && count == 0 && needed == 0
    }
    fn host(&self, pid: u32) -> Option<(Handle, User)> {
        if !self.manager.single(pid) { return None; }
        host(pid)
    }
    fn same_logon(&self, expected: &User) -> bool {
        target(self.owner, expected.session, self.action == Action::Resume).as_ref() == Some(expected)
    }
    fn change(&self, action: Action) -> bool {
        match action {
            Action::Plan => return false,
            Action::Pause => {
                // Journal every accepted request immediately. A pending stop
                // may finish even if the next status query fails or times out.
                let mut status = [0; 7];
                return unsafe { ControlService(self.handle.0, 1, &mut status) } != 0;
            }
            Action::Resume => {
                if unsafe { StartServiceW(self.handle.0, 0, null()) } == 0 { return false; }
            }
        }
        let until = Instant::now() + Duration::from_secs(2);
        while let Some(current) = self.status() {
            if current.state == 4 { return true; }
            if Instant::now() >= until { break; }
            std::thread::sleep(Duration::from_millis(50));
        }
        false
    }
}

#[cfg(test)]
mod tests {
    use super::*;

    #[test]
    fn windows_x64_layout_and_sid_bounds() {
        assert_eq!(size_of::<ServiceStatus>(), 36);
        assert_eq!(size_of::<Entry>(), 56);
        let mut data = [0u8; 64];
        let addr = data.as_ptr() as usize + 16;
        data[..8].copy_from_slice(&addr.to_ne_bytes());
        data[16..28].copy_from_slice(&[1, 1, 0, 0, 0, 0, 0, 5, 21, 0, 0, 0]);
        assert_eq!(sid(&data, 0).as_deref(), Some(&data[16..28]));
        assert!(sid(&data[..27], 0).is_none());
        data[17] = 16;
        assert!(sid(&data, 0).is_none());
        data[..8].copy_from_slice(&usize::MAX.to_ne_bytes());
        assert!(sid(&data, 0).is_none());
    }

    // Explicit, read-only smoke test for the native bindings. Does not
    // require elevation and does not request any service control rights.
    #[test]
    #[ignore = "queries local Windows service metadata"]
    fn read_only_service_inventory() {
        let (_, me) = host(std::process::id()).expect("read test process identity");
        let scm = Manager::open().expect("enumerate active service hosts");
        assert!(!scm.pids.is_empty());
        let mut status_count = 0;
        let mut no_dependents = 0;
        let mut token_count = 0;
        let mut same_session = 0;
        let mut same_logon = 0;
        let mut same_sid = 0;
        let mut single = 0;
        for (name, snapshot) in &scm.names {
            if let Some(service) = scm.service(name, Action::Plan, me.session) {
                if service.status() == Some(*snapshot) { status_count += 1; }
                if service.no_dependents() { no_dependents += 1; }
            }
            if scm.single(snapshot.pid) { single += 1; }
            if let Some((_, actual)) = host(snapshot.pid) {
                token_count += 1;
                if actual.session == me.session { same_session += 1; }
                if actual.sid == me.sid { same_sid += 1; }
                if me.owns(&actual) { same_logon += 1; }
            }
        }
        println!("active={} per_user={} candidates={} verified={} no_dependents={} single_host={}",
            scm.pids.len(), scm.peers.len(), scm.names.len(), status_count, no_dependents, single);
        println!("readable={} session_matches={} account_matches={} logon_matches={} unique_suffix={}",
            token_count, same_session, same_sid, same_logon, scm.suffix(&me).is_some());
    }
}
