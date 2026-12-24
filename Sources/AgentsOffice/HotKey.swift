import Carbon.HIToolbox

/// Başka bir uygulama öndeyken de çalışan kısayol. Erişilebilirlik izni gerektirmez.
final class HotKey {
    private let action: () -> Void
    private var key: EventHotKeyRef?
    private var handler: EventHandlerRef?

    /// Kısayolu başka bir uygulama tutuyorsa nil döner.
    init?(_ code: Int, modifiers: Int, action: @escaping () -> Void) {
        self.action = action
        var pressed = EventTypeSpec(eventClass: OSType(kEventClassKeyboard), eventKind: UInt32(kEventHotKeyPressed))
        InstallEventHandler(GetApplicationEventTarget(), { _, _, me in
            Unmanaged<HotKey>.fromOpaque(me!).takeUnretainedValue().action()
            return noErr
        }, 1, &pressed, Unmanaged.passUnretained(self).toOpaque(), &handler)
        let id = EventHotKeyID(signature: 0x4F464953, id: 1) // "OFIS"
        guard RegisterEventHotKey(UInt32(code), UInt32(modifiers), id, GetApplicationEventTarget(), 0, &key) == noErr else { return nil }
    }

    deinit {
        if let key { UnregisterEventHotKey(key) }
        if let handler { RemoveEventHandler(handler) }
    }
}
