namespace OfficeCore;

/// <summary>
/// Ofis önde değilken ekranın altında takılan ekip: o an işi olan herkes gelir, gruplaşır, sohbet eder.
/// Yalnızca karar verir; çizmek ve pencereleri taşımak uygulamanın işidir. Zamanlar ms, uzaklıklar ekran noktası.
/// Ne konuşacakları `Chatter`'da. Mac'teki karşılığı `Crew.swift`.
/// </summary>
public sealed class Crew(Func<double, double, double>? random = null)
{
    /// `Web/crew.js` her biri için resim üretir. `Call` ve `Wait` seni bekleyenindir, başında ünlem olur; `Wave` selamlaşmaktır.
    public enum Pose { Walk, Stand, Listen, Talk, Laugh, Cheer, Dance, Wave, Call, Wait, Work, Watch, Coffee, Play, Sleep, Stuck }
    /// Yer azsa önce gelenler alınır.
    public enum Mood { Waiting, Stuck, Working, Background, Done }

    public sealed record Member
    {
        public required string Id { get; init; }
        /// Yalnızca robotlarda dolu.
        public string? Owner { get; init; }
        public string? Robot { get; init; }
        public Mood Mood { get; init; }
        /// Bekliyor ama kullanıcı az önce sohbetini açtı; el sallamaz.
        public bool Seen { get; init; }
        public string Name { get; init; } = "";
        public string Doing { get; init; } = "";
        public string? Step { get; init; }
        public string? OpenId { get; init; }
        internal Activity Activity { get; init; }
        internal string? File { get; init; }
        internal int Minutes { get; init; }
        internal double Since { get; init; }

        internal bool Calls => Mood == Mood.Waiting && !Seen;
        /// Balonun rengi.
        public string Tone => Calls ? "waiting" : Mood == Mood.Stuck ? "stuck" : "calm";
    }

    public sealed record Speech(string Title, string Detail);

    /// <summary>Ekranda görünen biri.</summary>
    /// <param name="X">Ayağının yeri, ekranın solundan.</param>
    /// <param name="Pace">Yürüme animasyonunun hızı; 1 normal.</param>
    public sealed record Figure(Member Who, Pose Pose, double X, bool FacesRight, double Pace, Speech? Says);

    private sealed class Actor
    {
        public required Member Who;
        public double X, Spot;
        public int Group;
        public Pose Pose = Pose.Walk;
        public bool FacesRight;
        public double Speed;
        /// Konuşmadığı zamanlarda ne yaptığı ve ne zaman değiştireceği.
        public Pose Habit = Pose.Stand;
        public double Until;
        /// Bacaklarını açmaya gittiği yer; sonra yerine döner.
        public double? Tour;
        public bool Entering = true, Greets, Held;
        /// İşi bitti, bu ana kadar oyalanır.
        public double? StaysUntil;
        /// Vedalaşacak; `Leaving` ise yola çıktı.
        public bool Gone, Leaving, Out;
        public int Calls;
        public double CallAt;
        /// Yere düşünce bir an durur.
        public double DazedUntil;

        public bool IsFree => Pose != Pose.Walk && Tour == null && !Entering && !Held && !Gone && !Leaving && !Who.Calls;
    }

    private enum Act { None, Leave, Move }

    /// <param name="TellsWork">Küçük satırda adının yanına ne yaptığı da yazılsın.</param>
    private sealed record Line(string Who, string Text, string? To, Pose Pose, Pose Others, bool TellsWork, Act Act, double Seconds);

    /// <summary>Aynı anda tek kişi konuşur; balonlar üst üste binmez.</summary>
    /// <param name="Small">Havadan sudan; önemli bir şey olursa yarım kalır.</param>
    private sealed record Talk(List<Line> Lines, bool Small, HashSet<string> Crowd)
    {
        public double Until { get; set; }
    }

    private enum News { Hello, Seen, Answered, Stuck, Freed, Done, Leave, Landed }
    private sealed record Cue(News News, string Id);

    /// Ekranın bu kadar dışında başlar ve biter.
    private const double Offstage = 40;
    /// Sohbeti açılan bekleyen bu süre boyunca yeniden el sallamaz.
    private const double Patience = 5 * 60_000;
    public const int Most = 14;
    /// Yan yana duranların, gruplar arasının ve ekran kenarının boşluğu; kenarda balon da sığar.
    private const double Gap = 58, Aisle = 125, Edge = 120;
    private const double Calm = 50, Bye = 85, Brisk = 110;

    private readonly Func<double, double, double> random = random ?? ((from, to) => from + Random.Shared.NextDouble() * (to - from));
    private readonly List<Actor> actors = [];
    private Dictionary<string, double> opened = [];
    private readonly List<Cue> cues = [];
    private Talk? talk;
    private double quietUntil, width;
    /// Ekibin toplandığı yer, ekran genişliğine oranla. Kullanıcı birini taşıyınca orası olur ve bir daha kendiliğinden değişmez.
    private double? center;
    private bool chosen, unsettled;
    private double moveAt, danceAt;
    private double? last;
    /// Son sohbet iş üstüneydi; sıradaki şaka olsun.
    private bool askedWork;
    /// Hangi söz kaçıncı sırada söylendi; aynı laflar dönüp durmasın.
    private Dictionary<string, int> said = [];
    private int turn;
    private string scream = "";

    // ---------------------------------------------------------------- kim ekranda

    /// <summary>Ajanların son durumu; saniyede bir çağrılır. `clock` ajanların zamanlarıyla aynı saat.</summary>
    public void Look(IReadOnlyList<OfficeAgent> agents, double now, double clock = 0)
    {
        opened = opened.Where(o => now - o.Value < Patience && agents.Any(a => a.Id == o.Key && a.State == AgentState.Waiting)).ToDictionary();
        var cast = Cast(agents, clock);
        var first = actors.Count == 0;
        foreach (var actor in actors)
        {
            if (cast.Find(m => m.Id == actor.Who.Id) is { } next) Refresh(actor, next, now);
            else Retire(actor, agents, now);
        }
        foreach (var member in cast) if (Find(member.Id) == null) Join(member, !first, now);
    }

    /// <summary>İşi olan herkes; sığmazsa önce bekleyen, takılan, çalışan, en son robotlar.</summary>
    private List<Member> Cast(IReadOnlyList<OfficeAgent> agents, double clock)
    {
        var room = width == 0 ? Most : Math.Min(Most, Math.Max(2, (int)(width / 90)));
        return agents.Where(a => a.State != AgentState.Idle).Select(agent =>
            {
                var mood = agent.StuckSince != null ? Mood.Stuck : agent.State switch { AgentState.Waiting => Mood.Waiting, AgentState.Background => Mood.Background, _ => Mood.Working };
                var isFile = agent is { Activity: Activity.Code, Detail: { Length: <= 24 } detail } && detail.Contains('.') && !detail.Contains(' ');
                return new Member
                {
                    Id = agent.Id, Owner = agent.ParentId, Robot = agent.ParentId == null ? null : agent.Role, Mood = mood, Seen = mood == Mood.Waiting && opened.ContainsKey(agent.Id),
                    Name = agent.Badge, Doing = agent.Bubble, Step = agent.Step, OpenId = agent.OpenId,
                    Activity = agent.Activity, File = isFile ? agent.Detail : null, Minutes = Math.Max(0, (int)((clock - agent.Since) / 60_000)), Since = agent.Since,
                };
            })
            .OrderBy(m => m.Owner == null ? (int)m.Mood : 9).ThenBy(m => Find(m.Id) == null ? 1 : 0).ThenBy(m => m.Since).ThenBy(m => m.Id, StringComparer.Ordinal)
            .Take(room).ToList();
    }

    private Actor? Find(string? id) => actors.Find(a => a.Who.Id == id);

    private void Join(Member member, bool greets, double now)
    {
        var actor = new Actor { Who = member, Greets = greets, CallAt = now, Habit = member.Calls ? Pose.Wait : Pose.Stand };
        // Robot sahibinin yanında durur.
        var beside = member.Owner == null ? -1 : actors.FindLastIndex(a => a.Who.Id == member.Owner || a.Who.Owner == member.Owner);
        actors.Insert(beside < 0 ? actors.Count : beside + 1, actor);
        unsettled = true;
    }

    private void Refresh(Actor actor, Member next, double now)
    {
        var old = actor.Who;
        actor.Who = next;
        if (actor.Gone || actor.StaysUntil != null)
        {
            (actor.Gone, actor.Leaving, actor.StaysUntil) = (false, false, null);
            unsettled = true;
        }
        if (next.Mood == old.Mood && next.Seen == old.Seen) return;
        (actor.Until, actor.Tour) = (now, null);
        if (next.Calls) (actor.Habit, actor.Calls, actor.CallAt) = (Pose.Wait, 0, now);
        else if (next.Mood == Mood.Stuck) Announce(News.Stuck, next.Id);
        else if (next.Mood != Mood.Waiting)
        {
            if (old.Mood == Mood.Waiting) Announce(News.Answered, next.Id);
            else if (old.Mood == Mood.Stuck) Announce(News.Freed, next.Id);
        }
    }

    /// <summary>Artık işi yok: bittiyse kutlar, biraz oyalanır, vedalaşır. Oturumu kapandıysa ya da yer kalmadıysa hemen vedalaşır.</summary>
    private void Retire(Actor actor, IReadOnlyList<OfficeAgent> agents, double now)
    {
        if (actor.Gone) return;
        var who = actor.Who;
        var agent = agents.FirstOrDefault(a => a.Id == who.Id);
        var finished = agent != null ? agent.State == AgentState.Idle : agents.Any(a => a.Id == who.Owner);
        if (finished && actor.StaysUntil == null)
        {
            var proud = who.Mood != Mood.Waiting;
            actor.Who = who with { Mood = Mood.Done };
            actor.StaysUntil = now + (!proud ? 4000 : who.Owner == null ? 25_000 : 8000);
            (actor.Until, actor.Tour) = (now, null);
            if (proud) Announce(News.Done, who.Id);
        }
        else if (!finished || now >= actor.StaysUntil)
        {
            actor.Gone = true;
            Announce(News.Leave, who.Id);
        }
    }

    // ---------------------------------------------------------------- kullanıcı

    /// <summary>Kullanıcı sohbetini açtı.</summary>
    public void Open(string id, double now)
    {
        if (Find(id) is not { Who.Calls: true } actor) return;
        opened[id] = now;
        actor.Who = actor.Who with { Seen = true };
        actor.Until = now;
        Announce(News.Seen, id);
    }

    /// <summary>Ofis öne geldi; bir dahaki sefere yeniden kenardan girerler.</summary>
    public void Vanish()
    {
        actors.Clear();
        cues.Clear();
        (talk, last) = (null, null);
        if (!chosen) center = null;
    }

    public void Grab(string id)
    {
        if (Find(id) is not { } actor) return;
        actor.Held = true;
        scream = One(Chatter.Screams);
        said[scream] = ++turn;
    }

    /// <summary>Taşınırken; ötekiler gözleriyle izler.</summary>
    public void Carry(string id, double x)
    {
        if (Find(id) is { } actor) actor.X = x;
    }

    /// <summary>Uzağa bırakılırsa ekip oraya toplanır. `elsewhere`: başka bir ekran; ötekiler oraya kenardan girer.</summary>
    public void Drop(string id, double x, double width, bool elsewhere, double now)
    {
        if (Find(id) is not { } actor) return;
        (actor.Held, actor.X, actor.Pose, actor.Tour, actor.DazedUntil) = (false, x, Pose.Stand, null, now + 900);
        this.width = width;
        if (elsewhere) foreach (var other in actors) if (other != actor) other.Entering = true;
        if (actor.Leaving) return;
        Arrange(now);
        if (!elsewhere && Math.Abs(x - actor.Spot) <= 120) return;
        center = Math.Min(Math.Max(center!.Value + (x - actor.Spot) / width, 0), 1);
        (chosen, unsettled) = (true, true);
        Announce(News.Landed, id);
    }

    // ---------------------------------------------------------------- sahne

    /// <summary>Sahneyi ilerletir. `hovered`: fare üstünde; durup kendini tanıtır, ötekiler susup ona bakar.</summary>
    public List<Figure> Step(double now, double width, string? hovered = null)
    {
        var elapsed = Math.Min(Math.Max(0, now - (last ?? now)), 250);
        last = now;
        if (unsettled || width != this.width)
        {
            this.width = width;
            Arrange(now);
        }
        Enter();
        var focus = actors.Find(a => a.Held) ?? (hovered == null ? null : Find(hovered));
        if (focus == null) Direct(now);
        else
        {
            if (talk != null) talk.Until += elapsed;
            quietUntil += elapsed;
        }
        foreach (var actor in actors) Move(actor, now, elapsed, actor.Who.Id == hovered, focus != null);
        actors.RemoveAll(a => a.Out);
        foreach (var actor in actors) Turn(actor, focus?.Who.Id);
        return actors.ConvertAll(a => Show(a, a.Who.Id == hovered, focus != null));
    }

    /// <summary>Dörder kişilik gruplar; herkesin yeri.</summary>
    private void Arrange(double now)
    {
        unsettled = false;
        if (center == null) (center, moveAt) = (random(0.55, 0.75), now + random(300, 600) * 1000);
        var staying = actors.FindAll(a => !a.Leaving);
        var n = staying.Count;
        if (n == 0) return;
        var groups = (n + 3) / 4;
        var full = (n - groups) * Gap + (groups - 1) * Aisle;
        var squeeze = Math.Min(1, Math.Max(1, width - 2 * Edge) / Math.Max(1, full));
        var total = full * squeeze;
        var at = Math.Min(Math.Max(center.Value * width - total / 2, Edge), Math.Max(Edge, width - Edge - total));
        var next = 0;
        for (var group = 0; group < groups; group++)
        {
            for (var k = 0; k < n / groups + (group < n % groups ? 1 : 0); k++)
            {
                if (next > 0) at += (k == 0 ? Aisle : Gap) * squeeze;
                (staying[next].Spot, staying[next].Group) = (at, group);
                next++;
            }
        }
    }

    /// <summary>Yeni gelenler yakın kenardan tek sıra girer.</summary>
    private void Enter()
    {
        var arriving = actors.FindAll(a => a.Entering);
        var fromRight = (center ?? 1) >= 0.35;
        if (!fromRight) arriving.Reverse();
        for (var k = 0; k < arriving.Count; k++)
        {
            var away = Offstage + k * 50;
            var a = arriving[k];
            (a.X, a.Pose, a.Speed, a.Entering) = (fromRight ? width + away : -away, Pose.Walk, Brisk, false);
        }
    }

    private void Move(Actor a, double now, double elapsed, bool hovered, bool hushed)
    {
        if (a.Held)
        {
            a.Pose = Pose.Walk;
            return;
        }
        if (hovered)
        {
            a.Until += elapsed;
            a.Pose = a.Who.Calls ? Pose.Wave : a.Pose == Pose.Walk ? Pose.Stand : a.Pose;
            return;
        }
        if (now < a.DazedUntil)
        {
            a.Pose = Pose.Stand;
            return;
        }
        var target = a.Leaving ? (a.X < width / 2 ? -Offstage : width + Offstage) : a.Tour ?? a.Spot;
        var distance = target - a.X;
        if (a.Leaving || Math.Abs(distance) > 0.5)
        {
            a.Speed = a.Leaving ? Bye : Math.Max(a.Pose == Pose.Walk ? a.Speed : 0, Math.Abs(distance) > 250 ? Brisk : Calm);
            var reach = a.Speed * elapsed / 1000;
            (a.Pose, a.FacesRight) = (Pose.Walk, distance > 0);
            if (Math.Abs(distance) > reach)
            {
                a.X += distance > 0 ? reach : -reach;
                return;
            }
            a.X = target;
            if (a.Leaving)
            {
                a.Out = true;
                return;
            }
            a.Until = a.Tour == null ? now : now + random(2, 5) * 1000;
            if (a.Tour != null) a.Habit = Pose.Stand;
            if (a.Greets)
            {
                a.Greets = false;
                Announce(News.Hello, a.Who.Id);
            }
        }
        if (now >= a.Until)
        {
            if (a.Tour == null) Idle(a, now);
            else a.Tour = null;
        }
        a.Pose = Stance(a, hushed);
    }

    /// <summary>Konuşmuyorken ne yapacağını seçer.</summary>
    private void Idle(Actor a, double now)
    {
        void Spend(Pose habit, double from, double to) => (a.Habit, a.Until) = (habit, now + random(from, to) * 1000);
        void Stretch()
        {
            // Grubun yakın ucundan dışarı; kimsenin üstünde durmasın.
            var spots = actors.Where(b => b.Group == a.Group && !b.Leaving).Select(b => b.Spot).DefaultIfEmpty(a.Spot).ToList();
            double left = spots.Min(), right = spots.Max(), away = random(45, 75);
            a.Tour = Math.Min(Math.Max(a.Spot < (left + right) / 2 ? left - away : right + away, Edge), Math.Max(Edge, width - Edge));
        }
        var roll = random(0, 1);
        switch (a.Who.Mood)
        {
            case Mood.Waiting when a.Who.Calls:
                if (a.Habit == Pose.Call) Spend(Pose.Wait, 8, 15); else Spend(Pose.Call, 6, 9);
                break;
            case Mood.Waiting or Mood.Done:
                if (roll < 0.4) Spend(Pose.Coffee, 8, 14); else if (roll < 0.7) Spend(Pose.Play, 8, 14); else Spend(Pose.Stand, 5, 10);
                break;
            case Mood.Stuck:
                Spend(Pose.Stuck, 10, 20);
                break;
            case Mood.Working:
                if (roll < 0.6) Spend(Pose.Work, 15, 35); else if (roll < 0.75) Spend(Pose.Coffee, 8, 14); else if (roll < 0.9) Spend(Pose.Stand, 5, 10); else Stretch();
                break;
            case Mood.Background:
                if (roll < 0.35) Spend(Pose.Watch, 8, 16); else if (roll < 0.55) Spend(Pose.Coffee, 8, 14); else if (roll < 0.75) Spend(Pose.Play, 10, 20);
                else if (roll < 0.9) Spend(Pose.Sleep, 12, 25); else Stretch();
                break;
        }
    }

    private Pose Stance(Actor a, bool hushed)
    {
        if (hushed || talk is not { Lines: [var line, ..] }) return a.Habit;
        if (line.Who == a.Who.Id) return line.Pose;
        return talk.Crowd.Contains(a.Who.Id) && !a.Who.Calls && a.Who.Mood != Mood.Stuck ? line.Others : a.Habit;
    }

    /// <summary>Konuşana, konuşan da konuştuğuna bakar; kimse konuşmuyorsa gruba dönerler.</summary>
    private void Turn(Actor a, string? looked)
    {
        if (a.Pose == Pose.Walk || a.Who.Id == looked) return;
        var line = talk?.Lines.FirstOrDefault();
        var id = looked ?? (line != null && line.Who == a.Who.Id ? line.To : talk?.Crowd.Contains(a.Who.Id) == true ? line?.Who : null);
        var group = actors.FindAll(b => b.Group == a.Group && !b.Leaving);
        var at = (id == null ? null : Find(id))?.X ?? group.Sum(b => b.Spot) / Math.Max(1, group.Count);
        if (Math.Abs(at - a.X) > 1) a.FacesRight = at > a.X;
    }

    private Figure Show(Actor a, bool hovered, bool hushed)
    {
        Speech? says = null;
        if (a.Held) says = new(scream, a.Who.Name);
        else if (hovered) says = new(a.Who.Name, a.Who.Step == null ? a.Who.Doing : a.Who.Doing + " · " + a.Who.Step);
        else if (!hushed && talk is { Lines: [var line, ..] } && line.Who == a.Who.Id) says = new(line.Text, line.TellsWork ? a.Who.Name + " · " + a.Who.Doing : a.Who.Name);
        return new Figure(a.Who, a.Pose, a.X, a.FacesRight, a.Held ? 2 : a.Pose == Pose.Walk ? a.Speed / 55 : 1, says);
    }

    // ---------------------------------------------------------------- sohbet

    private void Announce(News news, string id)
    {
        var cue = new Cue(news, id);
        if (!cues.Contains(cue)) cues.Add(cue);
    }

    private int Pick(int count) => Math.Min(count - 1, (int)random(0, count));

    /// <summary>Hiç söylenmemişlerden biri; hepsi söylendiyse en eskilerden biri.</summary>
    private int Fresh(string[] texts)
    {
        var all = Enumerable.Range(0, texts.Length);
        var fresh = all.Where(i => !said.ContainsKey(texts[i])).ToList();
        var choices = fresh.Count > 0 ? fresh : all.OrderBy(i => said[texts[i]]).ThenBy(i => i).Take((texts.Length + 2) / 3).ToList();
        return choices[Pick(choices.Count)];
    }

    private string One(string[] texts) => texts[Fresh(texts)];
    private string About(Actor waiting) => One([.. Chatter.Gossip.Select(t => Chatter.Fill(t, waiting.Who.Name))]);
    private string[] Topic(string[][] topics) => topics[Fresh([.. topics.Select(t => t[0])])];
    private string Any(string[] texts) => texts[Pick(texts.Length)];

    /// <summary>Sırayı yönetir: önce olan biten, sonra seni bekleyenler, en son havadan sudan.</summary>
    private void Direct(double now)
    {
        if (talk != null)
        {
            if (now < talk.Until) return;
            talk.Lines.RemoveAt(0);
            var urgent = talk.Small && (cues.Count > 0 || Caller(now) != null);
            if (!urgent && talk.Lines is [var next, ..] && Find(next.Who) != null)
            {
                Begin(next, now);
                return;
            }
            talk = null;
            quietUntil = now + (actors.Count > 1 ? random(25, 35) : random(40, 80)) * 1000;
        }
        while (cues.Count > 0)
        {
            var cue = cues[0];
            cues.RemoveAt(0);
            if (Report(cue) is not { } lines) continue;
            Start(lines, false, now);
            return;
        }
        if (Caller(now) is { } caller)
        {
            Start(CallOut(caller, now), false, now);
            return;
        }
        if (now < quietUntil) return;
        if (SmallTalk(now) is { } chat) Start(chat, true, now);
        else quietUntil = now + 3000;
    }

    private void Start(List<Line> lines, bool small, double now)
    {
        var group = Find(lines[0].Who)?.Group;
        talk = new Talk(lines, small, actors.Where(a => a.Group == group && !a.Leaving).Select(a => a.Who.Id).ToHashSet());
        Begin(lines[0], now);
    }

    private void Begin(Line line, double now)
    {
        talk!.Until = now + line.Seconds * 1000;
        turn++;
        if (said.Count > 1500) said = said.Where(s => turn - s.Value < 750).ToDictionary(); // isimli sözler birikmesin
        said[line.Text] = turn;
        switch (line.Act)
        {
            case Act.Leave:
                if (Find(line.Who) is { Gone: true } actor) actor.Leaving = unsettled = true;
                break;
            case Act.Move:
                (center, moveAt, unsettled) = (random(0.2, 0.8), now + random(300, 600) * 1000, true);
                break;
        }
    }

    private static Line Say(Actor who, string text, Actor? to = null, Pose pose = Pose.Talk, Pose others = Pose.Listen, bool tellsWork = false, Act act = Act.None, double? seconds = null) =>
        new(who.Who.Id, text, to?.Who.Id, pose, others, tellsWork, act, seconds ?? Math.Max(2.2, 1.4 + 0.065 * text.Length));

    /// <summary>Grubundan sohbet edebilecek biri.</summary>
    private Actor? Mate(Actor of)
    {
        var free = actors.FindAll(a => a != of && a.Group == of.Group && a.IsFree);
        return free.Count == 0 ? null : free[Pick(free.Count)];
    }

    /// <summary>Ekranda olup sesini duyurma sırası gelen, en uzun süredir bekleyen.</summary>
    private Actor? Caller(double now) =>
        actors.Where(a => a.Who.Calls && now >= a.CallAt && !a.Gone && a.X >= 0 && a.X <= width).OrderBy(a => a.Who.Since).ThenBy(a => a.Who.Id, StringComparer.Ordinal).FirstOrDefault();

    /// <summary>Cevap gelmedikçe araları açılır; her ikincisinde bir arkadaşı da seslenir.</summary>
    private List<Line> CallOut(Actor who, double now)
    {
        var count = who.Calls++;
        who.CallAt = now + Math.Min(25 + 20.0 * count, 120) * 1000;
        List<Line> lines = [Say(who, Chatter.Calls[count % Chatter.Calls.Length], pose: Pose.Wave, tellsWork: true, seconds: 5)];
        if (count % 2 == 1 && Mate(who) is { } friend)
            lines.Add(Say(friend, One([.. Chatter.Backup.Select(t => Chatter.Fill(t, who.Who.Name))]), who, Pose.Wave, seconds: 4));
        return lines;
    }

    /// <summary>Olan bitenin sohbeti; artık geçerli değilse yok.</summary>
    private List<Line>? Report(Cue cue)
    {
        if (Find(cue.Id) is not { } actor) return null;
        var who = actor.Who;
        var friend = Mate(actor);
        var isRobot = who.Robot != null;
        var busy = who.Mood is Mood.Working or Mood.Background;
        List<Line> Answer(string text, Pose pose = Pose.Talk, Pose others = Pose.Listen) => friend == null ? [] : [Say(friend, text, actor, pose, others)];
        switch (cue.News)
        {
            case News.Hello when !actor.Gone:
                if (cues.Count > 2) return null; // kalabalık gelirken tek tek selamlaşılmaz; haberler sırada beklemesin
                if (isRobot) return [Say(actor, "Bip! Göreve hazırım.", friend, Pose.Wave, Pose.Wave), .. Answer("Hoş geldin!", Pose.Wave)];
                return [Say(actor, "Selam!", friend, Pose.Wave, Pose.Wave), .. Answer("Hoş geldin! Ne iş?"), Say(actor, Chatter.About(who)[0], friend, tellsWork: true)];
            case News.Seen when who.Seen:
                return [Say(actor, "Geldi sonunda!", friend, Pose.Cheer)];
            case News.Answered when busy:
                return [Say(actor, "Cevap geldi, devam!", friend, Pose.Cheer)];
            case News.Stuck when who.Mood == Mood.Stuck:
                return [Say(actor, "Takıldım galiba…", friend, Pose.Stuck, tellsWork: true), .. Answer(One(Chatter.Comfort))];
            case News.Freed when busy:
                return [Say(actor, "Açıldım, devam!", friend, Pose.Cheer, Pose.Cheer)];
            case News.Done when who.Mood == Mood.Done:
                return [Say(actor, isRobot ? "Bip! Görev tamam." : "Bitti!", friend, Pose.Cheer, Pose.Cheer, seconds: 3), .. Answer(One(Chatter.Praise), Pose.Cheer, Pose.Cheer)];
            case News.Leave when actor.Gone:
                // Kalabalık dağılıyorsa tek tek vedalaşılmaz.
                if (cues.Count > 2)
                {
                    actor.Leaving = unsettled = true;
                    return null;
                }
                return [Say(actor, isRobot ? "Bip bip!" : "Ben kaçtım!", friend, Pose.Wave, Pose.Wave, act: Act.Leave), .. Answer("Görüşürüz!", Pose.Wave, Pose.Wave)];
            case News.Landed:
                return [Say(actor, actors.Count > 1 ? "Burası güzelmiş, toplanın!" : "Burası güzelmiş.", pose: Pose.Wave)];
            default: return null;
        }
    }

    private List<Line>? SmallTalk(double now)
    {
        var free = actors.FindAll(a => a.IsFree);
        if (free.Count == 0) return null;
        var a = free[Pick(free.Count)];
        var roll = random(0, 1);
        var waiting = actors.Find(w => w.Who.Calls);
        if (Mate(a) is not { } b)
        {
            if (waiting != null) return [Say(a, About(waiting), waiting)];
            return [roll < 0.5 ? Say(a, Any(Chatter.About(a.Who)), tellsWork: true) : Say(a, One(Chatter.Alone))];
        }
        if (!chosen && waiting == null && now >= moveAt)
        {
            var words = Topic(Chatter.Walks);
            return [Say(a, words[0], b), Say(b, words[1], a, act: Act.Move)];
        }
        if (b.Habit == Pose.Sleep)
        {
            var words = Topic(Chatter.Naps);
            return [Say(a, words[0], b), Say(b, words[1], a, others: Pose.Laugh)];
        }
        if (b.Who.Mood == Mood.Stuck)
            return [Say(a, "İyi misin?", b), Say(b, Chatter.About(b.Who)[0], a, Pose.Stuck), Say(a, One(Chatter.Comfort), b)];
        if (waiting != null && roll < 0.25)
            return [Say(a, About(waiting), b), Say(b, One(Chatter.Shrugs), a)];
        if (roll < 0.35 && now >= danceAt)
        {
            danceAt = now + 600_000;
            return [Say(a, One(Chatter.Dances), b, Pose.Dance, Pose.Dance), Say(a, "♪ ♫ ♪", b, Pose.Dance, Pose.Dance, seconds: 6)];
        }
        if (a.Who.Robot != null)
        {
            if (b.Who.Robot != null) return Chat(Topic(Chatter.Bips), a, b);
            (a, b) = (b, a); // soruyu insan sorar
        }
        askedWork = !askedWork && roll < 0.5;
        if (askedWork)
        {
            var asks = b.Who.Robot != null ? "Rapor ver." : One(Chatter.Questions);
            return [Say(a, asks, b), Say(b, Any(Chatter.About(b.Who)), a, tellsWork: true), Say(a, One(Chatter.Replies), b)];
        }
        return Chat(Topic(Chatter.Jokes), a, b);
    }

    /// <summary>Satırları sırayla söylerler, sonuncusuna gülünür.</summary>
    private static List<Line> Chat(string[] texts, Actor a, Actor b) => [.. texts.Select((text, n) => n == texts.Length - 1
        ? Say(n % 2 == 0 ? a : b, text, n % 2 == 0 ? b : a, others: Pose.Laugh, seconds: 3.5)
        : Say(n % 2 == 0 ? a : b, text, n % 2 == 0 ? b : a))];
}
