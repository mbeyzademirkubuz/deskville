namespace OfficeCore;

/// <summary>
/// Ofis önde değilken ekranın altında gezen karakter: kim gelecek, nerede duracak, ne yapıp ne diyecek?
/// Yalnızca karar verir; çizmek ve pencereyi taşımak uygulamanın işidir. Zamanlar ms, uzaklıklar ekran noktası. Mac'teki karşılığı `Stroll.swift`.
/// </summary>
public sealed class Stroll(Func<double, double, double>? random = null)
{
    /// `Web/stroll.js` her biri için resim üretir.
    public enum Pose { Walk, Stand, Wave, Work, Watch, Coffee, Play, Sleep, Stuck }
    public enum Mood { Waiting, Stuck, Working, Background, Idle }

    /// <param name="Robot">Yalnızca robotlarda dolu.</param>
    public sealed record Visitor(string Id, string? Robot, Mood Mood, string Name, string Doing, string? OpenId);

    public sealed record Speech(string Title, string Detail);

    /// <summary>O an ekranda görünen.</summary>
    /// <param name="X">Ayağının yeri, ekranın solundan.</param>
    /// <param name="Pace">Yürüme animasyonunun hızı; 1 normal.</param>
    public sealed record Scene(Visitor Visitor, Pose Pose, double X, bool FacesRight, double Pace = 1, Speech? Says = null);

    private abstract record Act
    {
        public sealed record Walk(double To, double Speed) : Act;
        public sealed record Rest(Pose Pose, double Until, Speech? Says, double QuietAt) : Act;
        public sealed record Held : Act;
    }

    /// Ekranın bu kadar dışında başlar ve biter.
    private const double Offstage = 40;
    /// Sohbeti açılan bekleyen bu süre boyunca yeniden el sallamaz.
    private const double Patience = 5 * 60_000;
    private const double Calm = 42, Brisk = 95, Hurried = 190;

    private readonly Func<double, double, double> random = random ?? ((from, to) => from + Random.Shared.NextDouble() * (to - from));
    private IReadOnlyList<OfficeAgent> agents = [];
    private Dictionary<string, double> opened = [];
    private Visitor? wanted;
    private Scene? scene;
    private Act act = new Act.Held();
    private double? last;
    private int waves;
    private bool hangOutNext, introduced;

    // ---------------------------------------------------------------- kim gelecek

    /// <summary>Ajanların son durumu; saniyede bir çağrılır.</summary>
    public void Look(IReadOnlyList<OfficeAgent> now, double ms)
    {
        agents = now;
        opened = opened.Where(o => ms - o.Value < Patience && agents.Any(a => a.Id == o.Key && a.State == AgentState.Waiting)).ToDictionary();
        wanted = Choose();
    }

    /// <summary>Kullanıcı ekrandakinin sohbetini açtı: bekleyense sıradaki gelsin.</summary>
    public void Open(double ms)
    {
        if (scene?.Visitor is not { Mood: Mood.Waiting } visitor) return;
        opened[visitor.Id] = ms;
        wanted = Choose();
    }

    /// <summary>Önce en uzun süredir bekleyen, sonra takılan, sonra çalışan. Ekrandaki, durumu değişmedikçe yerini korur.</summary>
    private Visitor? Choose()
    {
        var owners = agents.Where(a => a.ParentId == null).ToList();
        var waiting = Oldest(owners.Where(a => a.State == AgentState.Waiting && !opened.ContainsKey(a.Id))).FirstOrDefault();
        // Sahibi de takılıysa robotu değil, sahibi gelir.
        var stuck = owners.Concat(agents.Where(a => a.ParentId != null)).FirstOrDefault(a => a.StuckSince != null);
        var agent = waiting ?? stuck ?? Latest(AgentState.Working) ?? Latest(AgentState.Background) ?? Latest(AgentState.Idle);
        return agent == null ? null : new Visitor(agent.Id, agent.ParentId == null ? null : agent.Role, MoodOf(agent), agent.Badge, agent.Bubble, agent.OpenId);

        static IEnumerable<OfficeAgent> Oldest(IEnumerable<OfficeAgent> some) => some.OrderBy(a => a.Since).ThenBy(a => a.Id, StringComparer.Ordinal);

        OfficeAgent? Latest(AgentState state)
        {
            var same = owners.Where(a => a.State == state && a.StuckSince == null).ToList();
            return same.Find(a => a.Id == scene?.Visitor.Id) ?? Oldest(same).LastOrDefault();
        }
    }

    private static Mood MoodOf(OfficeAgent agent) => agent.StuckSince != null ? Mood.Stuck : agent.State switch
    {
        AgentState.Working => Mood.Working,
        AgentState.Waiting => Mood.Waiting,
        AgentState.Background => Mood.Background,
        _ => Mood.Idle,
    };

    // ---------------------------------------------------------------- ne yapacak

    /// <summary>Ofis öne geldi; bir dahaki sefere yeniden sağdan girer.</summary>
    public void Vanish() => (scene, last) = (null, null);

    public void Grab() => act = new Act.Held();

    public void Drop(double x, double ms)
    {
        if (scene != null) scene = scene with { X = x };
        act = new Act.Rest(Pose.Stand, ms + 900, null, ms);
        hangOutNext = false;
    }

    /// <summary>Sahneyi ilerletir. `hovered`: fare üstünde; tıklanabilsin diye durup kim olduğunu söyler.</summary>
    public Scene? Step(double ms, double width, bool hovered = false)
    {
        var elapsed = Math.Min(Math.Max(0, ms - (last ?? ms)), 250);
        last = ms;
        if ((scene ?? Enter(width)) is not { } current) return null;

        if (current.Visitor.Id != wanted?.Id)
        {
            // En yakın kenardan çabucak çıkar, sıradaki sağdan girer.
            if (act is not Act.Held) act = new Act.Walk(current.X < width / 2 ? -Offstage : width + Offstage, Hurried);
        }
        else if (wanted != current.Visitor)
        {
            var changed = wanted.Mood != current.Visitor.Mood;
            current = current with { Visitor = wanted, Says = changed ? null : current.Says };
            if (changed)
            {
                Begin();
                if (act is not Act.Held) Settle(wanted, ms);
            }
        }

        if (act is Act.Held) current = current with { Pose = Pose.Walk, Pace = 2, Says = null };
        else if (hovered && current.Visitor.Id == wanted?.Id)
        {
            var pose = current.Visitor.Mood == Mood.Waiting ? Pose.Wave : current.Pose == Pose.Walk ? Pose.Stand : current.Pose;
            current = current with { Pose = pose, Says = new Speech(current.Visitor.Name, current.Visitor.Doing) };
            if (act is Act.Rest rest) act = rest with { Until = rest.Until + elapsed, QuietAt = rest.QuietAt + elapsed };
        }
        else if (act is Act.Walk walk)
        {
            double distance = walk.To - current.X, reach = walk.Speed * elapsed / 1000;
            current = current with { Pose = Pose.Walk, Pace = walk.Speed / 55, Says = null, FacesRight = distance != 0 ? distance > 0 : current.FacesRight };
            if (Math.Abs(distance) > reach) current = current with { X = current.X + (distance > 0 ? reach : -reach) };
            else if (wanted != null && wanted.Id == current.Visitor.Id)
            {
                current = current with { X = walk.To };
                Settle(wanted, ms);
            }
            else return scene = null;
        }
        else if (act is Act.Rest rest)
        {
            current = current with { Pose = rest.Pose, Pace = 1, Says = ms < rest.QuietAt ? rest.Says : null };
            if (ms >= rest.Until) Wander(current.X, current.FacesRight, width);
        }
        return scene = current;
    }

    private Scene? Enter(double width)
    {
        if (wanted == null) return null;
        Begin();
        var urgent = wanted.Mood is Mood.Waiting or Mood.Stuck;
        act = new Act.Walk(width * random(0.62, 0.82), urgent ? Brisk : Calm * 1.4);
        return new Scene(wanted, Pose.Walk, width + Offstage, FacesRight: false);
    }

    private void Begin() => (waves, hangOutNext, introduced) = (0, false, false);

    /// <summary>Sola doğru gezinir, kenara gelince döner.</summary>
    private void Wander(double x, bool facesRight, double width)
    {
        double near = width * 0.1, far = width * 0.88;
        var right = x <= near || (x < far && facesRight);
        act = new Act.Walk(Math.Min(Math.Max(x + (right ? 1 : -1) * random(110, 340), near), far), Calm);
    }

    private static readonly string[] Calls = ["Yardımın lazım!", "Bakar mısın?", "Hâlâ buradayım!", "Beni unutma!"];

    private void Settle(Visitor visitor, double ms)
    {
        Act.Rest For(Pose pose, double seconds, string? title = null, double spoken = 0) => new(pose, ms + seconds * 1000,
            title == null ? null : new Speech(title, visitor.Name + (title == visitor.Doing ? "" : " · " + visitor.Doing)), ms + spoken * 1000);
        var hello = introduced ? null : visitor.Doing;
        switch (visitor.Mood)
        {
            case Mood.Waiting when hangOutNext:
                // El sallamalar arasında kendi kendine takılır; cevap gelmedikçe araları açılır.
                hangOutNext = false;
                act = For(random(0, 1) < 0.5 ? Pose.Coffee : Pose.Play, Math.Min(10 + 8 * waves, 70));
                break;
            case Mood.Waiting:
                act = For(Pose.Wave, 7, Calls[waves % Calls.Length], 7);
                waves++;
                hangOutNext = true;
                break;
            case Mood.Stuck: act = For(Pose.Stuck, 30, "Takıldım galiba…", 6); break;
            case Mood.Working: act = For(Pose.Work, random(25, 50), hello, 4); break;
            case Mood.Background: act = For(Pose.Watch, random(25, 50), hello, 4); break;
            case Mood.Idle: act = For(Pose.Sleep, random(60, 120)); break;
        }
        introduced = true;
    }
}
