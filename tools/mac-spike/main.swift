// Experiments E1, E2 and E6 of MACOS_FEASIBILITY.md. Throw-away code, not part of EvoMute.
// Records no sound and opens no microphone. See README.md for the commands.

import AudioToolbox
import CoreAudio
import Foundation

setvbuf(stdout, nil, _IOLBF, 0)

// MARK: - Core Audio properties

struct AudioError: Error, CustomStringConvertible {
    let description: String
}

typealias Selector4 = AudioObjectPropertySelector

func address(_ selector: Selector4, _ scope: AudioObjectPropertyScope = kAudioObjectPropertyScopeGlobal)
    -> AudioObjectPropertyAddress {
    AudioObjectPropertyAddress(mSelector: selector, mScope: scope, mElement: kAudioObjectPropertyElementMain)
}

func read<T>(_ object: AudioObjectID, _ selector: Selector4, _ initial: T,
             _ scope: AudioObjectPropertyScope = kAudioObjectPropertyScopeGlobal) -> T? {
    var target = address(selector, scope)
    var value = initial
    var size = UInt32(MemoryLayout<T>.size)
    let status = withUnsafeMutablePointer(to: &value) {
        AudioObjectGetPropertyData(object, &target, 0, nil, &size, $0)
    }
    return status == noErr ? value : nil
}

func write<T>(_ object: AudioObjectID, _ selector: Selector4, _ newValue: T,
              _ scope: AudioObjectPropertyScope) throws {
    var target = address(selector, scope)
    var value = newValue
    let status = withUnsafePointer(to: &value) {
        AudioObjectSetPropertyData(object, &target, 0, nil, UInt32(MemoryLayout<T>.size), $0)
    }
    if status != noErr { throw AudioError(description: "set property failed: OSStatus \(status)") }
}

func isSettable(_ object: AudioObjectID, _ selector: Selector4, _ scope: AudioObjectPropertyScope) -> Bool {
    var target = address(selector, scope)
    var settable: DarwinBoolean = false
    return AudioObjectHasProperty(object, &target)
        && AudioObjectIsPropertySettable(object, &target, &settable) == noErr && settable.boolValue
}

func readList(_ object: AudioObjectID, _ selector: Selector4,
              _ scope: AudioObjectPropertyScope = kAudioObjectPropertyScopeGlobal) -> [AudioObjectID] {
    var target = address(selector, scope)
    var size: UInt32 = 0
    guard AudioObjectGetPropertyDataSize(object, &target, 0, nil, &size) == noErr, size > 0 else { return [] }
    var list = [AudioObjectID](repeating: 0, count: Int(size) / MemoryLayout<AudioObjectID>.size)
    guard AudioObjectGetPropertyData(object, &target, 0, nil, &size, &list) == noErr else { return [] }
    return Array(list.prefix(Int(size) / MemoryLayout<AudioObjectID>.size))
}

func readText(_ object: AudioObjectID, _ selector: Selector4) -> String? {
    let none: Unmanaged<CFString>? = nil
    guard let result = read(object, selector, none), let text = result else { return nil }
    return text.takeRetainedValue() as String
}

func fourCharacters(_ code: UInt32) -> String {
    String(bytes: [24, 16, 8, 0].map { UInt8((code >> UInt32($0)) & 0xFF) }, encoding: .ascii) ?? "\(code)"
}

// MARK: - Outputs

let system = AudioObjectID(kAudioObjectSystemObject)
let output = kAudioObjectPropertyScopeOutput
let muteSelector = kAudioDevicePropertyMute
let volumeSelector = kAudioHardwareServiceDeviceProperty_VirtualMainVolume

func defaultOutput() -> AudioObjectID? {
    read(system, kAudioHardwarePropertyDefaultOutputDevice, AudioObjectID(0)).flatMap { $0 == 0 ? nil : $0 }
}

func name(_ device: AudioObjectID) -> String { readText(device, kAudioObjectPropertyName) ?? "?" }
func uid(_ device: AudioObjectID) -> String { readText(device, kAudioDevicePropertyDeviceUID) ?? "?" }
func isMuted(_ device: AudioObjectID) -> Bool? { read(device, muteSelector, UInt32(0), output).map { $0 != 0 } }
func volume(_ device: AudioObjectID) -> Float32? { read(device, volumeSelector, Float32(0), output) }

// MARK: - Journal: written before the change, undone only if the value is still ours

enum Method: String, Codable, CaseIterable { case flag, volume }

struct Journal: Codable {
    let device: String
    let method: Method
    let volume: Float32?
}

let folder = FileManager.default.homeDirectoryForCurrentUser
    .appendingPathComponent("Library/Application Support/EvoMuteSpike", isDirectory: true)
let journalFile = folder.appendingPathComponent("journal.json")

func supports(_ device: AudioObjectID, _ method: Method) -> Bool {
    isSettable(device, method == .flag ? muteSelector : volumeSelector, output)
}

func mute(_ device: AudioObjectID, _ method: Method) throws {
    try FileManager.default.createDirectory(at: folder, withIntermediateDirectories: true)
    let entry = Journal(device: uid(device), method: method, volume: volume(device))
    try JSONEncoder().encode(entry).write(to: journalFile, options: .atomic)
    switch method {
    case .flag: try write(device, muteSelector, UInt32(1), output)
    case .volume: try write(device, volumeSelector, Float32(0), output)
    }
}

/// True when nothing is left to undo.
func restore() -> Bool {
    guard FileManager.default.fileExists(atPath: journalFile.path) else { return true }
    do {
        let entry = try JSONDecoder().decode(Journal.self, from: Data(contentsOf: journalFile))
        guard let device = readList(system, kAudioHardwarePropertyDevices).first(where: { uid($0) == entry.device })
        else {
            print("device is gone, journal kept: \(entry.device)")
            return false
        }
        switch entry.method {
        case .flag:
            if isMuted(device) == true { try write(device, muteSelector, UInt32(0), output) }
        case .volume:
            if let now = volume(device), now < 0.01, let old = entry.volume {
                try write(device, volumeSelector, old, output)
            }
        }
        try FileManager.default.removeItem(at: journalFile)
        return true
    } catch {
        print("restore failed: \(error)")
        return false
    }
}

func isSilenced(_ device: AudioObjectID, _ method: Method) -> Bool {
    method == .flag ? isMuted(device) == true : (volume(device) ?? 1) < 0.01
}

// MARK: - Helper processes

func now() -> Double { Double(DispatchTime.now().uptimeNanoseconds) / 1e6 }

func waitUntil(_ milliseconds: Double, _ condition: () -> Bool) -> Double? {
    let start = now()
    while now() - start < milliseconds {
        if condition() { return now() - start }
        usleep(2000)
    }
    return condition() ? now() - start : nil
}

func launch(_ arguments: [String], output pipe: Pipe? = nil) throws -> Process {
    let process = Process()
    process.executableURL = Bundle.main.executableURL
    process.arguments = arguments
    if let pipe { process.standardOutput = pipe }
    try process.run()
    return process
}

/// Waits for the process to end, for any reason, then restores.
func watchdog(_ pid: pid_t) -> Never {
    signal(SIGINT, SIG_IGN)
    signal(SIGHUP, SIG_IGN)
    signal(SIGPIPE, SIG_IGN)
    let source = DispatchSource.makeProcessSource(identifier: pid, eventMask: .exit, queue: .main)
    let finish = {
        // A device may be busy for a moment, so one failure is not the end.
        for _ in 0..<50 where !restore() { usleep(100_000) }
        exit(0)
    }
    source.setEventHandler(handler: finish)
    source.activate()
    if kill(pid, 0) != 0 { finish() }
    FileHandle.standardOutput.write(Data("ready\n".utf8))
    dispatchMain()
}

/// Mutes and stays until it is killed. With a watchdog, mutes only once that one is watching.
func hold(_ method: Method, withWatchdog: Bool) throws -> Never {
    guard let device = defaultOutput() else { throw AudioError(description: "no default output") }
    if withWatchdog {
        let pipe = Pipe()
        _ = try launch(["watchdog", "\(getpid())"], output: pipe)
        guard !pipe.fileHandleForReading.availableData.isEmpty else {
            throw AudioError(description: "the watchdog did not start")
        }
    }
    try mute(device, method)
    while true { sleep(60) }
}

// MARK: - E1

func experiment1(_ rounds: Int) throws {
    _ = restore()
    guard let device = defaultOutput() else { throw AudioError(description: "no default output") }
    print("output: \(name(device)), transport \(transport(device)), rounds \(rounds)")
    guard isMuted(device) != true, (volume(device) ?? 1) > 0.05 else {
        print("The output is muted or nearly silent. Raise the volume first.")
        exit(1)
    }
    var failed = false
    for method in Method.allCases {
        guard supports(device, method) else {
            print("\(method.rawValue): NOT SUPPORTED by this output")
            continue
        }
        let original = volume(device)

        // Without a watchdog: does the change outlive the process? Ctrl+C must not stop us before the restore.
        signal(SIGINT, SIG_IGN)
        let lone = try launch(["hold", method.rawValue])
        let muted = waitUntil(3000) { isSilenced(device, method) }
        kill(lone.processIdentifier, SIGKILL)
        lone.waitUntilExit()
        sleep(1)
        let outlives = isSilenced(device, method)
        let undone = restore()
        signal(SIGINT, SIG_DFL)
        guard muted != nil, undone else {
            print("\(method.rawValue): FAILED, muting \(muted != nil ? "worked" : "did not work"), undone: \(undone)")
            failed = true
            continue
        }
        print("\(method.rawValue): silence outlives a killed process: \(outlives ? "YES" : "no")")

        var times: [Double] = []
        for round in 1...rounds {
            let holder = try launch(["hold", method.rawValue, "--watchdog"])
            let silent = waitUntil(3000) { isSilenced(device, method) }
            kill(holder.processIdentifier, SIGKILL)
            let back = waitUntil(5000) {
                !isSilenced(device, method) && !FileManager.default.fileExists(atPath: journalFile.path)
            }
            holder.waitUntilExit()
            let sameVolume = abs((volume(device) ?? 0) - (original ?? 0)) < 0.02
            if silent != nil, let back, sameVolume {
                times.append(back)
            } else {
                print("  round \(round): FAILED (muted: \(silent != nil), back: \(back != nil), volume kept: \(sameVolume))")
                failed = true
                _ = restore()
            }
        }
        times.sort()
        let summary = times.isEmpty ? "" : String(
            format: ", kill to restored: median %.0f ms, max %.0f ms", times[times.count / 2], times[times.count - 1])
        print("\(method.rawValue): restored \(times.count) of \(rounds)\(summary)")
    }
    print(failed ? "E1: FAILED" : "E1: no failure on this output (log-off, sleep and unplugging are tested by hand)")
    exit(failed ? 1 : 0)
}

func transport(_ device: AudioObjectID) -> String {
    fourCharacters(read(device, kAudioDevicePropertyTransportType, UInt32(0)) ?? 0)
}

func showOutputs() {
    let current = defaultOutput()
    for device in readList(system, kAudioHardwarePropertyDevices)
    where !readList(device, kAudioDevicePropertyStreams, output).isEmpty {
        let rate = read(device, kAudioDevicePropertyNominalSampleRate, Float64(0)) ?? 0
        print("\(device == current ? "*" : " ") \(name(device)) | transport \(transport(device)) | mute "
            + "\(supports(device, .flag) ? "yes" : "NO") | volume \(supports(device, .volume) ? "yes" : "NO") | \(Int(rate)) Hz")
    }
}

// MARK: - E2 and E6: who records, and what happens to the output meanwhile

final class Watcher: NSObject {
    private let clock = DateFormatter()
    private var recording: [pid_t: String] = [:]
    private var playing: [pid_t: String] = [:]
    private var outputState = ""
    private var polls = 0

    override init() {
        super.init()
        clock.dateFormat = "HH:mm:ss.SSS"
        for event in ["WillStartListening", "StartedListening", "DidEnterDictationMode", "DidExitDictationMode"] {
            DistributedNotificationCenter.default().addObserver(
                self, selector: #selector(dictation(_:)),
                name: Notification.Name("DictationIMNotification" + event), object: nil,
                suspensionBehavior: .deliverImmediately)
        }
    }

    func log(_ text: String) { print("\(clock.string(from: Date()))  \(text)") }

    @objc private func dictation(_ note: Notification) { log("APPLE DICTATION  \(note.name.rawValue)") }

    func poll() {
        polls += 1
        var recorders: [pid_t: String] = [:]
        var players: [pid_t: String] = [:]
        for process in readList(system, kAudioHardwarePropertyProcessObjectList) {
            let records = read(process, kAudioProcessPropertyIsRunningInput, UInt32(0)) == 1
            let plays = read(process, kAudioProcessPropertyIsRunningOutput, UInt32(0)) == 1
            guard records || plays, let pid = read(process, kAudioProcessPropertyPID, pid_t(0)) else { continue }
            let label = "\(readText(process, kAudioProcessPropertyBundleID) ?? "no bundle id") (pid \(pid))"
            if records {
                let inputs = readList(process, kAudioProcessPropertyDevices, kAudioObjectPropertyScopeInput)
                recorders[pid] = label + " from " + inputs.map { "\(name($0)) [\(transport($0))]" }.joined(separator: ", ")
            }
            if plays { players[pid] = label }
        }
        report("RECORDS", &recording, recorders)
        report("plays", &playing, players)

        if let device = defaultOutput() {
            let rate = Int(read(device, kAudioDevicePropertyNominalSampleRate, Float64(0)) ?? 0)
            let level = volume(device).map { "\(Int(($0 * 100).rounded())) %" } ?? "none"
            let state = "\(name(device)) | muted \(isMuted(device).map { "\($0)" } ?? "unknown") | volume \(level) | \(rate) Hz"
            if state != outputState { log("output   \(state)"); outputState = state }
        }
    }

    private func report(_ verb: String, _ known: inout [pid_t: String], _ current: [pid_t: String]) {
        for (pid, label) in current where known[pid] == nil { log("\(verb)  START  \(label)") }
        for (pid, label) in known where current[pid] == nil { log("\(verb)  stop   \(label)") }
        known = current
    }

    func summary(seconds: Double) {
        var usage = rusage()
        getrusage(RUSAGE_SELF, &usage)
        let cpu = Double(usage.ru_utime.tv_sec + usage.ru_stime.tv_sec)
            + Double(usage.ru_utime.tv_usec + usage.ru_stime.tv_usec) / 1e6
        log(String(format: "polls %d, CPU %.2f %% of one core", polls, 100 * cpu / max(seconds, 1)))
    }
}

func watch(_ minutes: Double) -> Never {
    let watcher = Watcher()
    let start = Date()
    watcher.log("watching; Ctrl+C ends")
    signal(SIGINT, SIG_IGN)
    let interrupt = DispatchSource.makeSignalSource(signal: SIGINT, queue: .main)
    let finish = {
        watcher.summary(seconds: Date().timeIntervalSince(start))
        exit(0)
    }
    interrupt.setEventHandler(handler: finish)
    interrupt.activate()
    let timer = Timer(timeInterval: 0.2, repeats: true) { _ in
        watcher.poll()
        if Date().timeIntervalSince(start) > minutes * 60 { finish() }
    }
    RunLoop.main.add(timer, forMode: .common)
    RunLoop.main.run()
    exit(0)
}

// MARK: - Commands

let arguments = Array(CommandLine.arguments.dropFirst())
do {
    switch arguments.first {
    case "outputs":
        showOutputs()
    case "e1":
        try experiment1(max(1, arguments.count > 1 ? Int(arguments[1]) ?? 50 : 50))
    case "watch":
        watch(arguments.count > 1 ? Double(arguments[1]) ?? 60 : 60)
    case "restore":
        exit(restore() ? 0 : 1)
    case "hold":
        guard arguments.count > 1, let method = Method(rawValue: arguments[1]) else { exit(2) }
        try hold(method, withWatchdog: arguments.contains("--watchdog"))
    case "watchdog":
        guard arguments.count > 1, let pid = pid_t(arguments[1]), pid > 1 else { exit(2) }
        watchdog(pid)
    default:
        print("outputs | e1 [rounds] | watch [minutes] | restore")
        exit(2)
    }
} catch {
    print("error: \(error)")
    exit(1)
}
