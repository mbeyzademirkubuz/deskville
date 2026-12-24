import AppKit
import OfficeCore
import UserNotifications

/// Mac bildirimleri. Bildirime tıklamak sohbeti açar.
final class Notifier: NSObject, UNUserNotificationCenterDelegate {
    enum Permission: String { case on, off, denied }

    private let open: (String) -> Void
    /// Paketlenmeden çalıştırılınca (swift run) bildirim merkezi yoktur.
    private let center = Bundle.main.bundleIdentifier == nil ? nil : UNUserNotificationCenter.current()

    init(open: @escaping (String) -> Void) {
        self.open = open
        super.init()
        center?.delegate = self
    }

    /// Gerekirse macOS izin sorar; sonucu ana iş parçacığında döner.
    func prepare(_ wanted: Bool, then report: @escaping (Permission) -> Void) {
        guard wanted, let center else { return report(.off) }
        center.requestAuthorization(options: [.alert, .sound]) { granted, error in
            if let error { NSLog("Bildirim izni alınamadı: %@", String(describing: error)) }
            DispatchQueue.main.async { report(granted ? .on : .denied) }
        }
    }

    func post(_ notice: Notice, withSound: Bool) {
        let agent = notice.agent, content = UNMutableNotificationContent()
        switch notice.kind {
        case .waiting:
            content.title = "\(agent.badge) seni bekliyor"
            content.body = agent.detail ?? agent.title
        case .done:
            content.title = "\(agent.badge) işini bitirdi"
            content.body = agent.title
        case .stuck:
            content.title = agent.parentId == nil ? "\(agent.badge) takılmış olabilir" : "\(agent.role) robotu takılmış olabilir"
            content.body = "15 dakikadır ilerlemiyor (\(agent.bubble)): \(agent.title)"
        }
        content.userInfo = ["openId": agent.openId ?? ""]
        if withSound && notice.kind != .done { content.sound = .default }
        center?.add(UNNotificationRequest(identifier: agent.parentId ?? agent.id, content: content, trigger: nil)) { error in
            if let error { NSLog("Bildirim gönderilemedi: %@", String(describing: error)) }
        }
    }

    /// Cevaplanan ya da yeniden çalışmaya başlayan oturumun eski bildirimi ortada kalmasın.
    func withdraw(_ ids: [String]) { center?.removeDeliveredNotifications(withIdentifiers: ids) }

    static func openSystemSettings() {
        if let url = URL(string: "x-apple.systempreferences:com.apple.Notifications-Settings.extension") { NSWorkspace.shared.open(url) }
    }

    func userNotificationCenter(_ center: UNUserNotificationCenter, willPresent notification: UNNotification,
                                withCompletionHandler handler: @escaping (UNNotificationPresentationOptions) -> Void) {
        handler([.banner, .list, .sound])
    }

    func userNotificationCenter(_ center: UNUserNotificationCenter, didReceive response: UNNotificationResponse,
                                withCompletionHandler handler: @escaping () -> Void) {
        let id = response.notification.request.content.userInfo["openId"] as? String ?? ""
        DispatchQueue.main.async { if !id.isEmpty { self.open(id) } }
        handler()
    }
}
