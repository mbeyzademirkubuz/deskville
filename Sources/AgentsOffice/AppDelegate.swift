import AppKit
import Carbon.HIToolbox

final class AppDelegate: NSObject, NSApplicationDelegate, NSMenuItemValidation {
    private var office: OfficeWindow?
    private var jumpKey: HotKey?

    func applicationDidFinishLaunching(_ notification: Notification) {
        UserDefaults.standard.register(defaults: [Setting.sound: false, Setting.onTop: false, Setting.notify: true, Setting.stroll: true])
        NSApp.mainMenu = makeMenu()
        office = OfficeWindow()
        office?.show()
        jumpKey = HotKey(kVK_ANSI_B, modifiers: controlKey | optionKey) { [weak self] in self?.office?.jumpToWaiting() }
        if jumpKey == nil { NSLog("Bekleyene atla kısayolu alınamadı, başka bir uygulama kullanıyor") }
        NSApp.activate(ignoringOtherApps: true)
    }

    func applicationShouldTerminateAfterLastWindowClosed(_ sender: NSApplication) -> Bool { true }

    func applicationWillTerminate(_ notification: Notification) { office?.saveNow() }

    @objc private func jumpToWaiting() { office?.jumpToWaiting() }
    @objc private func lookForUpdate() { office?.lookForUpdate() }
    @objc private func toggleOnTop() { office?.setOnTop(!UserDefaults.standard.bool(forKey: Setting.onTop)) }
    @objc private func toggleNotify() { office?.setNotify(!UserDefaults.standard.bool(forKey: Setting.notify)) }
    @objc private func toggleSound() { office?.setSound(!UserDefaults.standard.bool(forKey: Setting.sound)) }

    @objc private func toggleStroll() { office?.setStroll(!UserDefaults.standard.bool(forKey: Setting.stroll)) }

    func validateMenuItem(_ item: NSMenuItem) -> Bool {
        if item.action == #selector(toggleOnTop) { item.state = UserDefaults.standard.bool(forKey: Setting.onTop) ? .on : .off }
        if item.action == #selector(toggleSound) { item.state = UserDefaults.standard.bool(forKey: Setting.sound) ? .on : .off }
        if item.action == #selector(toggleNotify) { item.state = UserDefaults.standard.bool(forKey: Setting.notify) ? .on : .off }
        if item.action == #selector(toggleStroll) { item.state = UserDefaults.standard.bool(forKey: Setting.stroll) ? .on : .off }
        return true
    }

    private func makeMenu() -> NSMenu {
        let bar = NSMenu()
        func add(_ title: String, _ items: [NSMenuItem]) {
            let holder = NSMenuItem()
            let menu = NSMenu(title: title)
            items.forEach(menu.addItem)
            holder.submenu = menu
            bar.addItem(holder)
        }
        let onTop = NSMenuItem(title: "Hep Üstte", action: #selector(toggleOnTop), keyEquivalent: "t")
        let sound = NSMenuItem(title: "Ses", action: #selector(toggleSound), keyEquivalent: "s")
        let notify = NSMenuItem(title: "Bildirimler", action: #selector(toggleNotify), keyEquivalent: "b")
        let jump = NSMenuItem(title: "Bekleyene Atla", action: #selector(jumpToWaiting), keyEquivalent: "b")
        let stroll = NSMenuItem(title: "Ekranda Gezen Ekip", action: #selector(toggleStroll), keyEquivalent: "")
        let update = NSMenuItem(title: "Güncellemelere Bak", action: #selector(lookForUpdate), keyEquivalent: "")
        jump.keyEquivalentModifierMask = [.control, .option]
        [onTop, sound, notify, jump, stroll, update].forEach { $0.target = self }
        add("Deskville", [
            jump,
            update,
            .separator(),
            NSMenuItem(title: "Deskville'i Gizle", action: #selector(NSApplication.hide(_:)), keyEquivalent: "h"),
            .separator(),
            NSMenuItem(title: "Deskville'den Çık", action: #selector(NSApplication.terminate(_:)), keyEquivalent: "q"),
        ])
        add("Görünüm", [onTop, stroll, notify, sound])
        add("Pencere", [
            NSMenuItem(title: "Küçült", action: #selector(NSWindow.performMiniaturize(_:)), keyEquivalent: "m"),
            NSMenuItem(title: "Kapat", action: #selector(NSWindow.performClose(_:)), keyEquivalent: "w"),
        ])
        return bar
    }
}
