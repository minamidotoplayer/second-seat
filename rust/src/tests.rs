//! Test the same policy and dispatch path with in-memory instances only.
//! No test opens the SCM, another process or a WTS token.

use super::*;
use std::cell::{ Cell, RefCell };
use std::rc::Rc;

const LOGON: u64 = 0x1234_5678_9abc;
const SUFFIX: u64 = 0x94ace;
const RUNNING: Status = Status { kind: 0xf0, state: 4, accepts: 1, pid: 815 };
const STOPPED: Status = Status { kind: 0xe0, state: 1, accepts: 0, pid: 0 };

fn child() -> User {
    User { session: 5, logon: LOGON, sid: vec![1, 2], logon_sid: Some(vec![8, 9]) }
}

struct Mock {
    state: Cell<Status>,
    reread: Option<Status>,
    reads: Cell<u32>,
    process: Option<User>,
    dependent: bool,
    current: bool,
    confirm: bool,
    after_stop: Option<Status>,
    calls: RefCell<Vec<Action>>,
}

impl Mock {
    fn new() -> Self {
        Self {
            state: Cell::new(RUNNING),
            reread: None,
            reads: Cell::new(0),
            process: Some(child()),
            dependent: false,
            current: true,
            confirm: true,
            after_stop: Some(STOPPED),
            calls: RefCell::new(Vec::new()),
        }
    }
}

impl Instance for Rc<Mock> {
    type Process = ();
    fn status(&self) -> Option<Status> {
        self.reads.set(self.reads.get()+1);
        if self.after_stop.is_none() && !self.calls.borrow().is_empty() { return None; }
        if self.reads.get() > 1 && self.reread.is_some() {
            return self.reread;
        }
        Some(self.state.get())
    }
    fn no_dependents(&self) -> bool { !self.dependent }
    fn host(&self, pid: u32) -> Option<((), User)> {
        assert_eq!(pid, RUNNING.pid);
        self.process.clone().map(|user|((), user))
    }
    fn same_logon(&self, expected: &User) -> bool { self.current && *expected == child() }
    fn change(&self, action: Action) -> bool {
        self.calls.borrow_mut().push(action);
        if !self.confirm { return false; }
        self.state.set(match action {
            Action::Pause => self.after_stop.unwrap_or(STOPPED),
            Action::Resume => RUNNING,
            Action::Plan => panic!("read-only"),
        });
        true
    }
}

#[test]
fn rejects_local_console_and_other_users() {
    assert!(valid_sessions(2, 5, 2));
    for (first, second, console) in [(0, 5, 0), (2, 0, 2), (2, 2, 2), (2, 5, 5), (2, 5, 7), (2, u32::MAX, 2), (u32::MAX, 5, u32::MAX)] {
        assert!(!valid_sessions(first, second, console));
    }
    let primary = User { session: 2, logon: 55, sid: vec![9], logon_sid: None };
    assert!(valid_users(&primary, &child()));
    assert!(!valid_users(&primary, &User { sid: primary.sid.clone(), ..child() }));
    assert!(!valid_users(&primary, &User { logon: 55, ..child() }));
    assert!(!valid_users(&primary, &User { logon: 0, ..child() }));
}

#[test]
fn process_needs_session_account_and_a_matching_logon() {
    let identity = child();
    assert!(identity.owns(&child()));
    assert!(identity.owns(&User { logon: 999, ..child() })); // linked token, same S-1-5-5
    assert!(identity.owns(&User { logon_sid: None, ..child() })); // same AuthenticationId
    assert!(!identity.owns(&User { logon: 999, logon_sid: None, ..child() }));
    assert!(!identity.owns(&User { logon: 999, logon_sid: Some(vec![1]), ..child() }));
    assert!(!identity.owns(&User { session: 2, ..child() }));
    assert!(!identity.owns(&User { sid: vec![9], ..child() }));
    let without_sid = User { logon_sid: None, ..child() };
    assert!(!without_sid.owns(&User { logon: 999, logon_sid: None, ..child() }));
}

#[test]
fn allowlist_and_unambiguous_suffix_only() {
    assert_eq!(parse_name("CDPUserSvc_94aCE"), Some((4, SUFFIX)));
    for bad in ["CDPUserSvc", "CDPUserSvc_0", "CDPUserSvc_", "CDPUserSvc_00001",
                "CDPUserSvc_ab_cd", "CDPUserSvc_0x555", "CDPUserSvc_+123",
                "CDPUserSvc_ab\\other", "CDPUserSvc_2ffffffffffffffff",
                "CDPUserSvc_123x", "CDPUserSvcX_123", "WinDefend_94ace",
                "WpnUserService_94ace", "TermService", "CaptureService_1\0x"] {
        assert_eq!(parse_name(bad), None);
    }
    let foreign = Status { pid: 45, ..RUNNING };
    let names = [
        ("CDPUserSvc_77", foreign),
        ("CaptureService_94ace", RUNNING),
        ("OneSyncSvc_94ace", RUNNING),
        ("OneSyncSvc_222", STOPPED),
        ("Other_111", RUNNING),
    ];
    assert_eq!(discover(names.into_iter(), |pid|pid == RUNNING.pid), Some(SUFFIX));
    assert_eq!(discover(names.into_iter(), |_|true), None);
    assert_eq!(discover(names.into_iter(), |_|false), None);
    assert_eq!(discover([("CaptureService_123", Status { kind: 0x60, ..RUNNING })].into_iter(), |_|true), None);
}

#[test]
fn no_actions_on_ambiguous_or_changing_hosts() {
    for case in [
        Mock { process: None, ..Mock::new() },
        Mock { process: Some(User { session: 2, ..child() }), ..Mock::new() },
        Mock { process: Some(User { sid: vec![9], ..child() }), ..Mock::new() },
        Mock { dependent: true, ..Mock::new() },
        Mock { current: false, ..Mock::new() },
        Mock { reread: Some(Status { pid: 34, ..RUNNING }), ..Mock::new() },
        Mock { reread: Some(STOPPED), ..Mock::new() },
    ] {
        let service = Rc::new(case);
        assert!(apply(&service, Action::Resume, &child()).is_none());
        service.reads.set(0);
        assert!(apply(&service, Action::Pause, &child()).is_none());
        assert!(service.calls.borrow().is_empty());
    }
}

#[test]
fn template_system_and_pending_services_are_excluded() {
    for kind in [0x10, 0x20, 0x50, 0x60, 0xc0, 0x1d0, 0x2e0] {
        assert!(!Status { kind, ..RUNNING }.eligible(Action::Pause));
        assert!(!Status { kind, ..STOPPED }.eligible(Action::Resume));
    }
    for kind in [0xd0, 0xe0, 0xf0] {
        assert!(Status { kind, ..RUNNING }.eligible(Action::Plan));
        assert!(Status { kind, ..STOPPED }.eligible(Action::Resume));
    }
    for state in [0, 2, 3, 5, 6, 7] {
        assert!(!Status { state, ..RUNNING }.eligible(Action::Pause));
        assert!(!Status { state, ..STOPPED }.eligible(Action::Resume));
    }
    assert!(!Status { pid: 0, ..RUNNING }.eligible(Action::Pause));
    assert!(!Status { accepts: 0, ..RUNNING }.eligible(Action::Pause));
    assert!(!Status { pid: 1, ..STOPPED }.eligible(Action::Resume));
}

#[test]
fn silent_defaults_and_stale_journals_do_nothing() {
    for (logon, suffix, mask) in [(LOGON, SUFFIX, 0), (0, SUFFIX, 15), (LOGON, 0, 15),
                                (LOGON+1, SUFFIX, 15), (LOGON, SUFFIX, 0xfffffff0)] {
        assert_eq!(visit::<Rc<Mock>>(Action::Resume, &child(), logon, suffix, mask, |_|panic!("unexpected SCM request")), 0);
    }
    let peers = [(SUFFIX, 815), (SUFFIX, 816), (12, 42)];
    assert!(owns_suffix(&peers, SUFFIX, |pid|pid == 816));
    assert!(!owns_suffix(&peers, SUFFIX, |pid|pid == 42));
    assert!(!owns_suffix(&peers, 0, |_|true));
    assert!(!owns_suffix(&[], SUFFIX, |_|true));
}

#[test]
fn plan_pause_and_resume_are_idempotent() {
    let capture = Rc::new(Mock::new());
    let dvr = Rc::new(Mock { state: Cell::new(STOPPED), ..Mock::new() });
    let sync = Rc::new(Mock { confirm: false, ..Mock::new() });
    let open = |name: &str|match name {
        "CaptureService_94ace" => Some(capture.clone()),
        "BcastDVRUserService_94ace" => Some(dvr.clone()),
        "CDPUserSvc_94ace" => None,
        "OneSyncSvc_94ace" => Some(sync.clone()),
        _ => panic!("non-allowlisted service"),
    };
    let run = |action, mask|visit(action, &child(), LOGON, SUFFIX, mask, open);
    let planned = run(Action::Plan, u32::MAX);
    assert_eq!(planned, 9);
    assert!(capture.calls.borrow().is_empty() && sync.calls.borrow().is_empty());
    let paused = run(Action::Pause, planned);
    assert_eq!(paused, 1);
    assert_eq!(run(Action::Pause, paused), 0);
    assert_eq!(run(Action::Resume, paused), 1);
    assert_eq!(run(Action::Resume, paused), 1);
    assert!(capture.calls.borrow()[..] == [Action::Pause, Action::Resume]);
    assert!(dvr.calls.borrow().is_empty());
    assert!(sync.calls.borrow()[..] == [Action::Pause]);
}

#[test]
fn accepted_stop_is_retained_even_if_pending_or_status_unavailable() {
    let pending = Status { state: 3, accepts: 0, ..RUNNING };
    for after_stop in [Some(pending), None] {
        let service = Rc::new(Mock { after_stop, ..Mock::new() });
        let run = |action| visit(action, &child(), LOGON, SUFFIX, 1, |_| Some(service.clone()));
        assert_eq!(run(Action::Pause), 1);
        assert_eq!(run(Action::Resume), 0);
        assert!(service.calls.borrow()[..] == [Action::Pause]);
        if after_stop.is_some() {
            service.state.set(STOPPED);
            assert_eq!(run(Action::Resume), 1);
            assert!(service.calls.borrow()[..] == [Action::Pause, Action::Resume]);
        }
    }
}

#[test]
fn verified_windows_trigger_restart_satisfies_restore_without_start() {
    let service = Rc::new(Mock::new());
    let run = |action| visit(action, &child(), LOGON, SUFFIX, 4, |_| Some(service.clone()));
    assert_eq!(run(Action::Pause), 4);
    service.state.set(RUNNING);
    assert_eq!(run(Action::Resume), 4);
    assert!(service.calls.borrow()[..] == [Action::Pause]);
}
