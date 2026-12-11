// حوّلني for macOS: fixes text typed on the wrong keyboard (Arabic ⇄ English) with one hotkey.
// No hotkey selection: converts the last typed word. With a selection: converts the selection.
// Build on a Mac with build.sh (needs Xcode Command Line Tools). macOS 13+.
import Cocoa
import Carbon
import ServiceManagement

let marker: Int64 = 0x48574C4E // tags our own synthetic keys so the tracker ignores them

func hasArabic(_ s: String) -> Bool { s.unicodeScalars.contains { (0x600...0x6FF).contains($0.value) } }

// Carbon modifier bits (what RegisterEventHotKey and UCKeyTranslate use) from event flags.
func carbonMods(_ f: CGEventFlags) -> UInt32 {
    var m = 0
    if f.contains(.maskCommand) { m |= cmdKey }
    if f.contains(.maskShift) { m |= shiftKey }
    if f.contains(.maskAlternate) { m |= optionKey }
    if f.contains(.maskControl) { m |= controlKey }
    return UInt32(m)
}

// MARK: - Keyboard layouts (read from the Mac itself, so any Arabic layout the user picked works)

struct Layout {
    let source: TISInputSource
    let data: CFData

    // What this key gives on this layout. mods: Carbon bits (shift 0x200, caps 0x400, option 0x800).
    func chars(_ code: UInt16, _ mods: UInt32) -> String {
        let ptr = unsafeBitCast(CFDataGetBytePtr(data), to: UnsafePointer<UCKeyboardLayout>.self)
        var dead: UInt32 = 0
        var len = 0
        var buf = [UniChar](repeating: 0, count: 8)
        let st = UCKeyTranslate(ptr, code, UInt16(kUCKeyActionDown), (mods >> 8) & 0xFF, UInt32(LMGetKbdType()),
                                OptionBits(1 << kUCKeyTranslateNoDeadKeysBit), &dead, 8, &len, &buf)
        return st == noErr ? String(utf16CodeUnits: buf, count: len) : ""
    }
}

enum Layouts {
    static func prop(_ s: TISInputSource, _ key: CFString) -> AnyObject? {
        guard let p = TISGetInputSourceProperty(s, key) else { return nil }
        return Unmanaged<AnyObject>.fromOpaque(p).takeUnretainedValue()
    }

    static func layout(_ s: TISInputSource) -> Layout? {
        guard let d = prop(s, kTISPropertyUnicodeKeyLayoutData) else { return nil }
        return Layout(source: s, data: d as! CFData)
    }

    // First enabled keyboard whose main language is `lang` ("ar" or "en").
    static func find(_ lang: String) -> Layout? {
        let filter = [kTISPropertyInputSourceCategory: kTISCategoryKeyboardInputSource,
                      kTISPropertyInputSourceIsSelectCapable: true] as CFDictionary
        let list = (TISCreateInputSourceList(filter, false)?.takeRetainedValue() as? [TISInputSource]) ?? []
        for s in list {
            if let langs = prop(s, kTISPropertyInputSourceLanguages) as? [String], langs.first == lang, let l = layout(s) { return l }
        }
        return nil
    }

    static func english() -> Layout? { find("en") ?? layout(TISCopyCurrentASCIICapableKeyboardLayoutInputSource().takeRetainedValue()) }
}

// Character ⇄ character map, for selected text (where the keys pressed are unknown).
struct CharMap {
    var toEn: [String: String] = [:], toAr: [String: String] = [:]

    init(ar: Layout, en: Layout) {
        for mods: UInt32 in [0, 0x200] {
            for code: UInt16 in 0..<128 {
                let a = ar.chars(code, mods), e = en.chars(code, mods)
                let printable = { (s: String) in !s.isEmpty && s.unicodeScalars.allSatisfy { $0.value >= 0x20 && $0.value != 0x7F } }
                guard printable(a), printable(e) else { continue }
                if toEn[a] == nil { toEn[a] = e }
                if toAr[e] == nil { toAr[e] = a }
            }
        }
        for i in 0..<10 { // Arabic and Persian digits → 0-9
            toEn[String(Character(Unicode.Scalar(UInt32(0x660 + i))!))] = String(i)
            toEn[String(Character(Unicode.Scalar(UInt32(0x6F0 + i))!))] = String(i)
        }
    }

    func convert(_ s: String) -> String {
        let map = hasArabic(s) ? toEn : toAr
        let u = s.unicodeScalars.map { String($0) } // scalars, so tashkeel and لا match on their own
        var out = "", i = 0
        while i < u.count {
            if i + 1 < u.count, let m = map[u[i] + u[i + 1]] { out += m; i += 2; continue } // لا is one key
            out += map[u[i]] ?? u[i]
            i += 1
        }
        return out
    }
}

// MARK: - Remembers the keys typed since the last click / app switch, so the last word converts exactly

struct Stroke { var text: String; let code: UInt16; let mods: UInt32 }

final class Tracker {
    var strokes: [Stroke] = []
    var hotkeyCode: UInt16 = 0, hotkeyMods: UInt32 = 0
    private var tap: CFMachPort?

    func start() {
        let mask: CGEventMask = (1 << CGEventType.keyDown.rawValue) | (1 << CGEventType.leftMouseDown.rawValue) | (1 << CGEventType.rightMouseDown.rawValue)
        tap = CGEvent.tapCreate(tap: .cgSessionEventTap, place: .headInsertEventTap, options: .listenOnly, eventsOfInterest: mask,
                                callback: { _, type, event, info in
                                    Unmanaged<Tracker>.fromOpaque(info!).takeUnretainedValue().handle(type, event)
                                    return Unmanaged.passUnretained(event)
                                }, userInfo: Unmanaged.passUnretained(self).toOpaque())
        guard let tap = tap else {
            // No Input Monitoring permission yet: try again until the user allows it.
            DispatchQueue.main.asyncAfter(deadline: .now() + 3) { [weak self] in self?.start() }
            return
        }
        CFRunLoopAddSource(CFRunLoopGetMain(), CFMachPortCreateRunLoopSource(nil, tap, 0), .commonModes)
        CGEvent.tapEnable(tap: tap, enable: true)
        NSWorkspace.shared.notificationCenter.addObserver(forName: NSWorkspace.didActivateApplicationNotification, object: nil, queue: .main) { [weak self] _ in
            self?.strokes.removeAll()
        }
    }

    func handle(_ type: CGEventType, _ e: CGEvent) {
        if type == .tapDisabledByTimeout || type == .tapDisabledByUserInput {
            if let tap = tap { CGEvent.tapEnable(tap: tap, enable: true) }
            return
        }
        if type != .keyDown { strokes.removeAll(); return } // a click moves the caret
        if e.getIntegerValueField(.eventSourceUserData) == marker { return }
        let code = UInt16(e.getIntegerValueField(.keyboardEventKeycode))
        let f = e.flags
        if code == hotkeyCode && carbonMods(f) == hotkeyMods { return } // the hotkey must not clear what it converts
        if code == 51 { // delete
            if let last = strokes.last, last.text.unicodeScalars.count == 1 { strokes.removeLast() } else { strokes.removeAll() }
            return
        }
        if f.contains(.maskCommand) || f.contains(.maskControl) { strokes.removeAll(); return } // shortcuts like ⌘V

        var len = 0
        var buf = [UniChar](repeating: 0, count: 8)
        e.keyboardGetUnicodeString(maxStringLength: 8, actualStringLength: &len, unicodeString: &buf)
        let text = String(utf16CodeUnits: buf, count: len)
        // Return, Tab, Esc, arrows, Home, forward delete...: the caret moved or the line ended.
        if text.isEmpty || text.unicodeScalars.contains(where: { $0.value < 0x20 || $0.value == 0x7F || (0xF700...0xF8FF).contains($0.value) }) {
            strokes.removeAll()
            return
        }
        var mods: UInt32 = 0
        if f.contains(.maskShift) { mods |= 0x200 }
        if f.contains(.maskAlphaShift) { mods |= 0x400 }
        if f.contains(.maskAlternate) { mods |= 0x800 }
        strokes.append(Stroke(text: text, code: code, mods: mods))
        if strokes.count > 300 { strokes.removeFirst(strokes.count - 300) }
    }

    // Converts the last word (and keeps the spaces after it) by the keys that typed it.
    // Changes the strokes too, so pressing again converts back.
    func convertLastWord(ar: Layout, en: Layout) -> (erase: Int, text: String)? {
        var end = strokes.count
        while end > 0 && strokes[end - 1].text == " " { end -= 1 }
        var start = end
        while start > 0 && strokes[start - 1].text != " " { start -= 1 }
        guard start < end else { return nil }
        let target = hasArabic(strokes[start..<end].map { $0.text }.joined()) ? en : ar
        var erase = 0, out = ""
        for i in start..<strokes.count {
            erase += strokes[i].text.count // shortcut: one delete per character; an app that deletes tashkeel with its letter would eat one extra
            if i < end {
                let c = target.chars(strokes[i].code, strokes[i].mods)
                if !c.isEmpty { strokes[i].text = c }
            }
            out += strokes[i].text
        }
        return (erase, out)
    }
}

// MARK: - Keys and clipboard

func postKey(_ code: CGKeyCode, _ flags: CGEventFlags = []) {
    let src = CGEventSource(stateID: .hidSystemState)
    src?.userData = marker
    for down in [true, false] {
        guard let e = CGEvent(keyboardEventSource: src, virtualKey: code, keyDown: down) else { continue }
        e.flags = flags
        e.setIntegerValueField(.eventSourceUserData, value: marker)
        e.post(tap: .cghidEventTap)
    }
}

func ruqaa(_ size: CGFloat) -> NSFont {
    if let url = Bundle.main.url(forResource: "Ruqaa", withExtension: "ttf"),
       let descs = CTFontManagerCreateFontDescriptorsFromURL(url as CFURL) as? [CTFontDescriptor], let d = descs.first,
       let name = CTFontDescriptorCopyAttribute(d, kCTFontNameAttribute) as? String {
        CTFontManagerRegisterFontsForURL(url as CFURL, .process, nil)
        if let f = NSFont(name: name, size: size) { return f }
    }
    return .systemFont(ofSize: size)
}

// MARK: - The app

final class App: NSObject, NSApplicationDelegate {
    static var shared: App!
    let tracker = Tracker()
    let defaults = UserDefaults.standard
    var statusItem: NSStatusItem!
    var hotKeyRef: EventHotKeyRef?
    var panel: Panel?
    var lastInput = "", lastOutput = ""
    var launchedAtLogin = false

    override init() { super.init(); App.shared = self }

    var enabled: Bool {
        get { defaults.object(forKey: "enabled") as? Bool ?? true }
        set { defaults.set(newValue, forKey: "enabled"); registerHotkey() }
    }
    var keyCode: UInt16 { UInt16(defaults.object(forKey: "keyCode") as? Int ?? 6) } // Z
    var mods: UInt32 { UInt32(defaults.object(forKey: "mods") as? Int ?? (controlKey | shiftKey)) }

    var startsAtLogin: Bool {
        get { SMAppService.mainApp.status == .enabled }
        set { try? newValue ? SMAppService.mainApp.register() : SMAppService.mainApp.unregister() }
    }

    var hotkeyLabel: String {
        var s = ""
        if mods & UInt32(controlKey) != 0 { s += "⌃" }
        if mods & UInt32(optionKey) != 0 { s += "⌥" }
        if mods & UInt32(shiftKey) != 0 { s += "⇧" }
        if mods & UInt32(cmdKey) != 0 { s += "⌘" }
        let k = (Layouts.english()?.chars(keyCode, 0) ?? "").uppercased().trimmingCharacters(in: .whitespaces)
        return s + (k.isEmpty ? "#\(keyCode)" : k)
    }

    func applicationWillFinishLaunching(_ n: Notification) {
        // shortcut: Apple's "launched as login item" flag; if a macOS version stops sending it, the window shows at login too
        let ev = NSAppleEventManager.shared().currentAppleEvent
        launchedAtLogin = ev?.eventID == AEEventID(kAEOpenApplication)
            && ev?.paramDescriptor(forKeyword: AEKeyword(keyAEPropData))?.enumCodeValue == OSType(keyAELaunchedAsLogInItem)
    }

    func applicationDidFinishLaunching(_ n: Notification) {
        statusItem = NSStatusBar.system.statusItem(withLength: NSStatusItem.squareLength)
        statusItem.button?.title = "ح"
        statusItem.button?.font = ruqaa(17)
        let menu = NSMenu()
        menu.addItem(withTitle: "فتح", action: #selector(showWindow), keyEquivalent: "").target = self
        menu.addItem(NSMenuItem.separator())
        menu.addItem(withTitle: "خروج", action: #selector(NSApplication.terminate(_:)), keyEquivalent: "")
        statusItem.menu = menu

        var spec = EventTypeSpec(eventClass: OSType(kEventClassKeyboard), eventKind: UInt32(kEventHotKeyPressed))
        InstallEventHandler(GetApplicationEventTarget(), { _, _, _ in
            DispatchQueue.main.async { App.shared.hotkeyPressed() }
            return noErr
        }, 1, &spec, nil, nil)

        // Accessibility: to send keys. Input Monitoring: to see the last word typed.
        _ = AXIsProcessTrustedWithOptions([kAXTrustedCheckOptionPrompt.takeUnretainedValue() as String: true] as CFDictionary)
        if !CGPreflightListenEventAccess() { _ = CGRequestListenEventAccess() }

        tracker.start()
        registerHotkey()
        if !launchedAtLogin { showWindow() }
    }

    func applicationShouldHandleReopen(_ sender: NSApplication, hasVisibleWindows flag: Bool) -> Bool {
        showWindow()
        return true
    }

    @objc func showWindow() {
        if panel == nil { panel = Panel(app: self) }
        NSApp.activate(ignoringOtherApps: true)
        panel?.window.makeKeyAndOrderFront(nil)
    }

    func registerHotkey(suspended: Bool = false) {
        if let r = hotKeyRef { UnregisterEventHotKey(r); hotKeyRef = nil }
        tracker.hotkeyCode = keyCode
        tracker.hotkeyMods = mods
        statusItem?.button?.toolTip = "حوّلني: " + (enabled ? hotkeyLabel : "موقوف")
        guard enabled && !suspended else { return }
        RegisterEventHotKey(UInt32(keyCode), mods, EventHotKeyID(signature: OSType(marker), id: 1), GetApplicationEventTarget(), 0, &hotKeyRef)
    }

    func setHotkey(_ code: UInt16, _ m: UInt32) {
        defaults.set(Int(code), forKey: "keyCode")
        defaults.set(Int(m), forKey: "mods")
        registerHotkey()
    }

    // The hotkey's own modifiers are still down: wait (up to 1 s) so they don't mix with the keys we send.
    func hotkeyPressed(tries: Int = 50) {
        let held: CGEventFlags = [.maskCommand, .maskControl, .maskAlternate, .maskShift]
        if tries > 0 && !CGEventSource.flagsState(.combinedSessionState).intersection(held).isEmpty {
            DispatchQueue.main.asyncAfter(deadline: .now() + 0.02) { self.hotkeyPressed(tries: tries - 1) }
            return
        }
        convert()
    }

    func convert() {
        guard let ar = Layouts.find("ar"), let en = Layouts.english() else { NSSound.beep(); return } // no Arabic keyboard added
        let pb = NSPasteboard.general
        let saved = pb.string(forType: .string)

        if let r = tracker.convertLastWord(ar: ar, en: en) {
            for _ in 0..<r.erase { postKey(51) }
            paste(r.text, restore: saved)
            TISSelectInputSource((hasArabic(r.text) ? ar : en).source)
            return
        }

        let before = pb.changeCount
        postKey(8, .maskCommand) // ⌘C
        waitForCopy(before, tries: 25) { selected in
            guard let s = selected, !s.isEmpty else { return } // nothing selected
            let result = s == self.lastOutput ? self.lastInput : CharMap(ar: ar, en: en).convert(s) // exact way back
            self.lastInput = s
            self.lastOutput = result
            self.paste(result, restore: saved)
            TISSelectInputSource((hasArabic(result) ? ar : en).source)
        }
    }

    func waitForCopy(_ before: Int, tries: Int, _ done: @escaping (String?) -> Void) {
        let pb = NSPasteboard.general
        if pb.changeCount != before { done(pb.string(forType: .string)); return }
        if tries == 0 { done(nil); return }
        DispatchQueue.main.asyncAfter(deadline: .now() + 0.02) { self.waitForCopy(before, tries: tries - 1, done) }
    }

    func paste(_ text: String, restore saved: String?) {
        let pb = NSPasteboard.general
        pb.clearContents()
        pb.setString(text, forType: .string)
        let ours = pb.changeCount
        postKey(9, .maskCommand) // ⌘V
        DispatchQueue.main.asyncAfter(deadline: .now() + 0.8) {
            // shortcut: only plain text is put back; images or files on the clipboard are lost
            guard pb.changeCount == ours, let saved = saved else { return }
            pb.clearContents()
            pb.setString(saved, forType: .string)
        }
    }
}

// MARK: - The window: dark gray, the name in Ruqaa, a few switches

final class Panel: NSObject, NSWindowDelegate {
    let app: App
    let window: NSWindow
    var hotkeyButton: NSButton!
    var monitor: Any?

    init(app: App) {
        self.app = app
        window = NSWindow(contentRect: NSRect(x: 0, y: 0, width: 340, height: 340),
                          styleMask: [.titled, .closable, .miniaturizable, .fullSizeContentView], backing: .buffered, defer: false)
        super.init()
        window.title = "حوّلني"
        window.titleVisibility = .hidden
        window.titlebarAppearsTransparent = true // the title bar takes the page's gray
        window.appearance = NSAppearance(named: .darkAqua)
        window.backgroundColor = NSColor(calibratedWhite: 43 / 255, alpha: 1)
        window.isReleasedWhenClosed = false
        window.delegate = self

        add(label("حوّلني", ruqaa(54), NSColor(white: 0.93, alpha: 1)), y: 225, h: 85)
        add(label("حدد النص في أي برنامج واضغط الاختصار", .systemFont(ofSize: 12), NSColor(white: 0.62, alpha: 1)), y: 198, h: 20)
        add(check("تفعيل الاختصار", app.enabled, #selector(toggleEnabled(_:))), y: 158, h: 24)
        hotkeyButton = NSButton(title: "", target: self, action: #selector(recordHotkey))
        hotkeyButton.bezelStyle = .rounded
        add(hotkeyButton, y: 115, h: 32)
        add(check("يشتغل مع تشغيل الماك", app.startsAtLogin, #selector(toggleLogin(_:))), y: 78, h: 24)
        add(label("صنع من قبل عوبد", ruqaa(16), NSColor(white: 0.47, alpha: 1)), y: 12, h: 30)
        updateHotkeyTitle()
        window.center()
    }

    func add(_ v: NSView, y: CGFloat, h: CGFloat) {
        v.frame = NSRect(x: 20, y: y, width: 300, height: h)
        window.contentView!.addSubview(v)
    }

    func label(_ text: String, _ font: NSFont, _ color: NSColor) -> NSTextField {
        let l = NSTextField(labelWithString: text)
        l.font = font
        l.textColor = color
        l.alignment = .center
        return l
    }

    func check(_ title: String, _ on: Bool, _ action: Selector) -> NSButton {
        let b = NSButton(checkboxWithTitle: title, target: self, action: action)
        b.state = on ? .on : .off
        b.userInterfaceLayoutDirection = .rightToLeft
        return b
    }

    func updateHotkeyTitle() { hotkeyButton.title = "تخصيص الاختصار:  " + app.hotkeyLabel }

    @objc func toggleEnabled(_ b: NSButton) { app.enabled = b.state == .on }

    @objc func toggleLogin(_ b: NSButton) {
        app.startsAtLogin = b.state == .on
        b.state = app.startsAtLogin ? .on : .off // show what macOS actually accepted
    }

    @objc func recordHotkey() {
        guard monitor == nil else { return }
        hotkeyButton.title = "اضغط الاختصار الجديد… (Esc للإلغاء)"
        app.registerHotkey(suspended: true) // so pressing the current hotkey can be recorded too
        monitor = NSEvent.addLocalMonitorForEvents(matching: .keyDown) { [weak self] e in
            guard let self = self else { return e }
            if e.keyCode == 53 { self.stopRecording(); return nil } // Esc
            let m = carbonMods(CGEventFlags(rawValue: UInt64(e.modifierFlags.rawValue)))
            guard m & UInt32(cmdKey | controlKey | optionKey) != 0 else { NSSound.beep(); return nil } // needs ⌃, ⌥ or ⌘
            self.app.setHotkey(e.keyCode, m)
            self.stopRecording()
            return nil
        }
    }

    func stopRecording() {
        if let m = monitor { NSEvent.removeMonitor(m); monitor = nil }
        app.registerHotkey()
        updateHotkeyTitle()
    }

    func windowWillClose(_ n: Notification) { if monitor != nil { stopRecording() } }
}

let delegate = App()
NSApplication.shared.delegate = delegate
NSApplication.shared.setActivationPolicy(.accessory) // menu bar only, no Dock icon
NSApplication.shared.run()
