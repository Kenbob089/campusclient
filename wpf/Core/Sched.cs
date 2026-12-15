using System;
using System.Collections.Generic;
using System.Globalization;

namespace CampusMidnight
{
    // One block of today: a class, lunch, a free period...
    class Slot
    {
        public Bell B;
        public RosterItem R;
        public Course C;
        public string Title = "";
        public bool IsClass, Free;
    }

    class DayPlan
    {
        public DateTime Date;
        public bool School;
        public string DayLabel = "";
        public string LabelFrom = "";       // "you set it" / "Campus calendar"
        public BellSchedule Sched;
        public List<Slot> Slots = new List<Slot>();
        public string DayKey = "";            // the column of your grid this day uses (B for "B Early Dismissal")
        public string SetName = "";          // which schedule is used today: Regular, Half day...
        public string WhyNot = "";          // shown when there is no school today
    }

    // Works out what the school day looks like from the bell schedules, the day rotation and the class list.
    static class Sched
    {
        public static string[] Labels(Settings cfg)
        {
            List<string> l = new List<string>();
            foreach (string p in (cfg.RotLabels ?? "").Split(','))
            {
                string t = p.Trim();
                if (t.Length > 0 && !l.Contains(t)) l.Add(t);
            }
            return l.ToArray();
        }

        public static string DayName(string label)
        {
            if (string.IsNullOrEmpty(label)) return "";
            if (label.IndexOf("day", StringComparison.OrdinalIgnoreCase) >= 0) return label;
            int n;
            if (int.TryParse(label, out n)) return "Day " + label;
            return label + " Day";
        }

        // every day label in play: the ones you typed, or the ones Campus gave each school day
        public static string[] AllLabels(Settings cfg, Snapshot snap)
        {
            if (cfg.RotOn) return Labels(cfg);
            List<string> l = new List<string>();
            if (snap != null) foreach (CalDay c in snap.CalDays) if (c.Label.Length > 0 && !l.Contains(c.Label)) l.Add(c.Label);
            l.Sort(StringComparer.OrdinalIgnoreCase);
            return l.ToArray();
        }

        static bool HasCampusCalendar(Snapshot snap)
        {
            return snap != null && snap.CalDays.Count >= 20;
        }

        public static bool IsSchoolDay(Settings cfg, Snapshot snap, DateTime d)
        {
            d = d.Date;
            DateTime endDay;
            if (cfg.SchoolEnd.Length > 0 && DateTime.TryParseExact(cfg.SchoolEnd, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out endDay) && d > endDay) return false;
            string dtype;
            if (cfg.DayTypes.TryGetValue(d.ToString("yyyy-MM-dd"), out dtype)) return dtype != "none";
            if (cfg.NoSchool.Contains(d.ToString("yyyy-MM-dd"))) return false;
            if (HasCampusCalendar(snap))
            {
                CalDay cd = snap.CalOn(d);
                if (d >= snap.CalLo && d <= snap.CalHi) return cd != null && cd.School;
            }
            return d.DayOfWeek != DayOfWeek.Saturday && d.DayOfWeek != DayOfWeek.Sunday;
        }

        // the rotation label (A, B, ...) for a date, or "" when there is none
        public static string LabelFor(Settings cfg, Snapshot snap, DateTime d, out string from)
        {
            from = "";
            d = d.Date;
            if (!IsSchoolDay(cfg, snap, d)) return "";
            string byHand;
            if (cfg.DayLetters.TryGetValue(d.ToString("yyyy-MM-dd"), out byHand) && byHand.Length > 0) { from = "set by you for this day"; return byHand; }
            if (cfg.RotOn)
            {
                string[] labels = Labels(cfg);
                DateTime anchor;
                if (labels.Length == 0 || !DateTime.TryParseExact(cfg.RotAnchor, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out anchor)) return "";
                int steps = 0, guard = 0;
                DateTime x = anchor;
                if (d >= anchor)
                {
                    while (x < d && guard++ < 900) { x = x.AddDays(1); if (IsSchoolDay(cfg, snap, x)) steps++; }
                }
                else
                {
                    while (x > d && guard++ < 900) { if (IsSchoolDay(cfg, snap, x)) steps--; x = x.AddDays(-1); }
                }
                int n = labels.Length;
                int idx = (((cfg.RotIndex + steps) % n) + n) % n;
                from = "set by you";
                return labels[idx];
            }
            if (snap != null)
            {
                CalDay cl = snap.CalOn(d);
                if (cl != null && cl.Label.Length > 0) { from = "from the Campus calendar"; return cl.Label; }
            }
            return "";
        }

        public static DateTime NextSchoolDay(Settings cfg, Snapshot snap, DateTime after)
        {
            DateTime d = after.Date.AddDays(1);
            for (int i = 0; i < 60; i++)
            {
                if (IsSchoolDay(cfg, snap, d)) return d;
                d = d.AddDays(1);
            }
            return after.Date.AddDays(1);
        }

        public static bool TermMatches(RosterItem r, string t)
        {
            if (string.IsNullOrEmpty(t) || r.Term.Length == 0) return true;
            return r.Term.IndexOf(t, StringComparison.OrdinalIgnoreCase) >= 0;
        }

        public static bool CourseApplies(Settings cfg, string course, string label)
        {
            if (string.IsNullOrEmpty(label)) return true;
            string v;
            if (cfg.CourseDays.TryGetValue(Settings.Slug(course), out v) && v.Length > 0)
            {
                foreach (string p in v.Split('+')) if (string.Equals(p.Trim(), label, StringComparison.OrdinalIgnoreCase)) return true;
                return false;
            }
            return true;
        }

        // does this class meet on this letter day? Uses your grid and period choices; classes without a period set are shown every day
        public static bool MeetsOn(Settings cfg, RosterItem ri, string label)
        {
            if (string.IsNullOrEmpty(label) || cfg.GridDays.Count == 0) return Applies(cfg, ri, label);
            string col = null;
            foreach (string d in cfg.GridDays) if (string.Equals(d, label, StringComparison.OrdinalIgnoreCase)) col = d;
            if (col == null)
            {
                int sp = label.IndexOf(' ');
                if (sp > 0) foreach (string d in cfg.GridDays) if (string.Equals(d, label.Substring(0, sp), StringComparison.OrdinalIgnoreCase)) col = d;
            }
            List<string> cells;
            if (col == null || !cfg.GridCells.TryGetValue(col, out cells)) return true;
            string slug = Settings.Slug(ri.Course);
            bool mapped = false;
            foreach (KeyValuePair<string, string> kv in cfg.PeriodMap)
            {
                if (!Settings.HasSlug(kv.Value, slug) || !kv.Key.EndsWith("#")) continue;
                mapped = true;
                if (cells.Contains(kv.Key.Substring(0, kv.Key.Length - 1))) return true;
            }
            return !mapped;
        }

        // does this class meet on a day with this label? Your own setting wins, then what Campus says about its placement
        public static bool Applies(Settings cfg, RosterItem ri, string label)
        {
            if (string.IsNullOrEmpty(label)) return true;
            string v;
            if (cfg.CourseDays.TryGetValue(Settings.Slug(ri.Course), out v) && v.Length > 0) return CourseApplies(cfg, ri.Course, label);
            if (cfg.RotOn) return true;
            bool named = false;
            foreach (Placement p in ri.Places)
            {
                if (p.SchedName.Length == 0) continue;
                named = true;
                if (Norm.Key(p.SchedName) == Norm.Key(label)) return true;
            }
            if (!named) return true;
            // if none of this student's classes use a schedule with this name, the name tells us nothing about their classes
            if (!LabelIsUsedByClasses(label, ri)) return true;
            return false;
        }

        // true if any class (not just this one) has a placement in a schedule called "label"
        static bool LabelIsUsedByClasses(string label, RosterItem self)
        {
            string k = Norm.Key(label);
            // only the classes of the same snapshot are looked at; ri.Places of all roster items come from the same load
            foreach (RosterItem other in Scope)
                foreach (Placement p in other.Places)
                    if (p.SchedName.Length > 0 && Norm.Key(p.SchedName) == k) return true;
            return false;
        }

        public static List<RosterItem> Scope = new List<RosterItem>();

        static bool PeriodMatches(RosterItem ri, string key, string term)
        {
            if (ri.Places.Count == 0) return Bell.KeyOf(ri.Period) == key;
            foreach (Placement p in ri.Places)
            {
                if (term.Length > 0 && p.Term.Length > 0 && p.Term.IndexOf(term, StringComparison.OrdinalIgnoreCase) < 0 && term.IndexOf(p.Term, StringComparison.OrdinalIgnoreCase) < 0) continue;
                if (Bell.KeyOf(p.Name) == key) return true;
            }
            return false;
        }

        // the class assigned to a period: your own choice first, then what Campus says
        public static RosterItem ClassFor(Settings cfg, Snapshot snap, string term, string schedName, Bell b, string day, out bool chosenNone)
        {
            chosenNone = false;
            string v;
            if (!cfg.PeriodMap.TryGetValue(Settings.PeriodKey(schedName, b.Label, day), out v))
                cfg.PeriodMap.TryGetValue(Settings.PeriodKey(schedName, b.Label, ""), out v);
            if (v != null)
            {
                // one period can name a class for each quarter: the one that meets in this term is the class
                bool free = false;
                foreach (string tok in v.Split('+'))
                {
                    if (tok == "-") { free = true; continue; }
                    foreach (RosterItem ri in snap.Roster)
                        if (!ri.Dropped && Settings.Slug(ri.Course) == tok && TermMatches(ri, term)) return ri;
                }
                if (free) { chosenNone = true; return null; }
            }
            // nothing is guessed: a period only has a class when you assigned one (or pressed Auto fill in the setup)
            return null;
        }

        public static Course CourseOf(Snapshot snap, RosterItem r, string term)
        {
            if (snap == null) return null;
            Course any = null;
            foreach (Course c in snap.Courses)
            {
                if (r.SectionId.Length > 0 && c.Section == r.SectionId)
                {
                    if (c.Term == term) return c;
                    if (any == null) any = c;
                }
            }
            if (any != null) return any;
            return snap.CourseFor("", r.Course);
        }

        // a saved schedule (half day...) puts its own times on the grid's rows; rows it leaves blank are skipped that day
        public static BellSchedule UserTimes(Settings cfg, BellSchedule baseSched, List<string> times)
        {
            BellSchedule v = new BellSchedule();
            v.Name = baseSched.Name; v.Id = baseSched.Id;
            foreach (Bell b in baseSched.Entries)
            {
                int row = -1;
                for (int i = 0; i < cfg.GridStarts.Count; i++)
                {
                    TimeSpan t;
                    if (Bell.TryTime(cfg.GridStarts[i], out t) && t == b.Start) { row = i; break; }
                }
                if (row < 0 || row >= times.Count) continue;
                string[] pr = times[row].Split('-');
                TimeSpan a, e;
                if (pr.Length != 2 || !Bell.TryTime(pr[0], out a) || !Bell.TryTime(pr[1], out e) || e <= a) continue;
                Bell nb = new Bell();
                nb.Label = b.Label; nb.Start = a; nb.End = e;
                v.Entries.Add(nb);
            }
            return v;
        }

        // early dismissal, late arrival...: Campus gives that day its own times, so move the grid's rows onto them
        static BellSchedule VariantTimes(Snapshot snap, BellSchedule baseSched, DateTime date)
        {
            string sid = "";
            CalDay cv = snap.CalOn(date);
            if (cv != null) sid = cv.SchedId;
            if (sid.Length == 0) return baseSched;
            BellSchedule auto = null;
            foreach (BellSchedule ab in snap.AutoBells) if (ab.Id == sid) { auto = ab; break; }
            if (auto == null) return baseSched;
            List<Bell> instr = new List<Bell>();
            foreach (Bell x in auto.Entries) if (!x.NonInstr) instr.Add(x);
            instr.Sort(delegate(Bell x, Bell y) { return x.Start.CompareTo(y.Start); });
            List<Bell> mine = new List<Bell>(baseSched.Entries);
            mine.Sort(delegate(Bell x, Bell y) { return x.Start.CompareTo(y.Start); });
            if (instr.Count != mine.Count)
            {
                // different number of blocks (a half day with fewer periods): match them up by the period number in the name
                Dictionary<string, Bell> byNum = new Dictionary<string, Bell>();
                foreach (Bell x in instr)
                {
                    System.Text.RegularExpressions.Match nm = System.Text.RegularExpressions.Regex.Match(x.Label ?? "", @"\d+");
                    if (nm.Success && !byNum.ContainsKey(nm.Value.TrimStart('0'))) byNum[nm.Value.TrimStart('0')] = x;
                }
                BellSchedule v2 = new BellSchedule();
                v2.Name = baseSched.Name; v2.Id = sid;
                foreach (Bell mb in mine)
                {
                    System.Text.RegularExpressions.Match nm = System.Text.RegularExpressions.Regex.Match(mb.Label ?? "", @"\d+");
                    Bell hit;
                    if (!nm.Success || !byNum.TryGetValue(nm.Value.TrimStart('0'), out hit)) continue;   // that block does not run today
                    Bell nb2 = new Bell();
                    nb2.Label = mb.Label; nb2.Start = hit.Start; nb2.End = hit.End;
                    v2.Entries.Add(nb2);
                }
                // only trust this when every block Campus lists for the day was found in the grid; otherwise keep the regular times
                // (dropping blocks on a guess is what made classes disappear)
                return (v2.Entries.Count >= 2 && v2.Entries.Count == instr.Count && byNum.Count == instr.Count) ? v2 : baseSched;
            }
            BellSchedule v = new BellSchedule();
            v.Name = baseSched.Name; v.Id = sid;
            for (int i = 0; i < mine.Count; i++)
            {
                Bell nb = new Bell();
                nb.Label = mine[i].Label; nb.Start = instr[i].Start; nb.End = instr[i].End;
                v.Entries.Add(nb);
            }
            return v;
        }

        // which schedule set a date uses: the one picked for that date, the one Campus names, the one set for that weekday, else null (the main one)
        public static GridSet SetFor(Settings cfg, DateTime date, string rawLabel)
        {
            if (cfg.Sets.Count == 0) return null;
            string dt;
            if (cfg.DayTypes.TryGetValue(date.ToString("yyyy-MM-dd"), out dt))
            {
                foreach (GridSet g in cfg.Sets) if (string.Equals(g.Name, dt, StringComparison.OrdinalIgnoreCase)) return g;
                if (string.Equals(dt, cfg.RegularName, StringComparison.OrdinalIgnoreCase) || dt == "Regular") return null;
            }
            string suffix = SuffixOf(cfg, rawLabel);
            if (suffix.Length > 0)
            {
                foreach (GridSet g in cfg.Sets) if (g.Auto.Length > 0 && string.Equals(g.Auto, suffix, StringComparison.OrdinalIgnoreCase)) return g;
                foreach (GridSet g in cfg.Sets) if (string.Equals(g.Name, suffix, StringComparison.OrdinalIgnoreCase)) return g;
                // "Early Dismissal" from Campus and a schedule you called "Half day" or "Early": close enough to be the same thing
                foreach (GridSet g in cfg.Sets)
                    if (g.Name.Length >= 4 && suffix.Length >= 4 && (suffix.IndexOf(g.Name, StringComparison.OrdinalIgnoreCase) >= 0 || g.Name.IndexOf(suffix, StringComparison.OrdinalIgnoreCase) >= 0)) return g;
                string kind = DayKind(suffix);
                if (kind.Length > 0)
                    foreach (GridSet g in cfg.Sets)
                        if (DayKind(g.Name + " " + g.Auto) == kind) return g;
            }
            foreach (GridSet g in cfg.Sets) if (g.Weekday >= 0 && g.Weekday == (int)date.DayOfWeek) return g;
            return null;
        }

        // what sort of special day a name describes: a short day, a late start, or an assembly-style day (or "" if it is not special)
        public static string DayKind(string s)
        {
            if (string.IsNullOrEmpty(s)) return "";
            const System.Text.RegularExpressions.RegexOptions o = System.Text.RegularExpressions.RegexOptions.IgnoreCase;
            if (System.Text.RegularExpressions.Regex.IsMatch(s, @"delay|late\s*(start|open|arriv)|\b(1|2|one|two)\s*-?\s*hour\s*(delay|late)|(start|open)\w*\s*late|\blate\b|\bdo\b", o)) return "late";
            if (System.Text.RegularExpressions.Regex.IsMatch(s, @"early|dismiss|half|short|minimum|noon|release|abbrev|\bshort(ened)?\b|\bpm\s*off\b", o)) return "short";
            if (System.Text.RegularExpressions.Regex.IsMatch(s, @"assembl|pep\s*rally|advisory|testing|exam|finals?|homeroom|rally", o)) return "assembly";
            return "";
        }

        // the part of a Campus day name that is not the letter or number of the day: "B Early Dismissal" and "Early Dismissal B" both give "Early Dismissal"
        public static string SuffixOf(Settings cfg, string rawLabel)
        {
            string lab = (rawLabel ?? "").Trim();
            if (lab.Length == 0) return "";
            string[] tok = System.Text.RegularExpressions.Regex.Split(lab, @"\s+");
            if (tok.Length == 1) return cfg.NoLetters ? lab : "";
            List<string> t = new List<string>(tok);
            Func<string, bool> isDay = delegate(string w)
            {
                string x = w.Trim('-', '(', ')', ':', ',');
                if (x.Length == 0) return true;
                foreach (string d in cfg.GridDays) if (string.Equals(d, x, StringComparison.OrdinalIgnoreCase)) return true;
                return x.Length <= 2 && char.IsLetterOrDigit(x[0]) && DayKind(x).Length == 0 && (x.Length == 1 || char.IsDigit(x[0]));
            };
            if (t.Count > 1 && isDay(t[0])) t.RemoveAt(0);
            else if (t.Count > 1 && isDay(t[t.Count - 1])) t.RemoveAt(t.Count - 1);
            else if (t.Count > 1) t.RemoveAt(0);   // the old behaviour: everything after the first word
            string res = string.Join(" ", t.ToArray()).Trim();
            // "A Day" is only a letter and the word Day: nothing special about it
            if (System.Text.RegularExpressions.Regex.IsMatch(res, @"^(day|schedule|rotation|regular( day)?|normal( day)?)$", System.Text.RegularExpressions.RegexOptions.IgnoreCase)) return "";
            return res;
        }

        // "B Early Dismissal" is still a B day: find the column of the grid (or of the set in use) it belongs to
        public static string KeyOf(Settings cfg, GridSet gs, string label)
        {
            if (string.IsNullOrEmpty(label)) return "";
            List<string> cols = gs != null ? gs.Days : cfg.GridDays;
            foreach (string d in cols) if (string.Equals(d, label, StringComparison.OrdinalIgnoreCase)) return d;
            foreach (string d in cfg.GridDays) if (string.Equals(d, label, StringComparison.OrdinalIgnoreCase)) return d;
            // the day can be any word of the name: "B Early Dismissal", "Early Dismissal - B", "2 Hour Delay Day 3"
            string[] words = label.Split(new char[] { ' ', '-', '(', ')', ':', ',' }, StringSplitOptions.RemoveEmptyEntries);
            foreach (string w in words)
            {
                foreach (string d in cols) if (string.Equals(d, w, StringComparison.OrdinalIgnoreCase)) return d;
                foreach (string d in cfg.GridDays) if (string.Equals(d, w, StringComparison.OrdinalIgnoreCase)) return d;
            }
            return label;
        }

        static readonly Dictionary<string, DayPlan> planCache = new Dictionary<string, DayPlan>();
        static Snapshot planSnap;

        // call after anything the plan depends on has changed (Settings.Save does this)
        public static void Invalidate() { planCache.Clear(); }

        public static DayPlan Plan(Settings cfg, Snapshot snap, string term, DateTime date)
        {
            if (!object.ReferenceEquals(planSnap, snap)) { planCache.Clear(); planSnap = snap; }
            string key = date.ToString("yyyyMMdd") + "|" + term;
            DayPlan hit;
            if (planCache.TryGetValue(key, out hit)) return hit;
            hit = BuildPlan(cfg, snap, term, date);
            planCache[key] = hit;
            return hit;
        }

        static DayPlan BuildPlan(Settings cfg, Snapshot snap, string term, DateTime date)
        {
            DayPlan p = new DayPlan();
            p.Date = date.Date;
            p.School = IsSchoolDay(cfg, snap, date);
            if (!p.School)
            {
                p.WhyNot = (date.DayOfWeek == DayOfWeek.Saturday || date.DayOfWeek == DayOfWeek.Sunday) ? "It is the weekend." : "No school.";
                return p;
            }
            string from;
            string rawLabel = LabelFor(cfg, snap, date, out from);
            p.DayLabel = cfg.NoLetters ? "" : rawLabel;
            p.LabelFrom = cfg.NoLetters ? "" : from;
            p.Sched = null;
            GridSet gs = SetFor(cfg, date, rawLabel);
            p.SetName = gs != null ? gs.Name : cfg.RegularName;
            p.DayKey = KeyOf(cfg, gs, p.DayLabel);
            if (gs != null) p.Sched = gs.ScheduleFor(p.DayLabel);
            string ds;
            if (gs == null && p.DayLabel.Length > 0 && cfg.DayScheds.TryGetValue(p.DayLabel, out ds) && cfg.OverrideDate != date.ToString("yyyy-MM-dd")) p.Sched = cfg.Find(ds);
            if (gs == null && p.Sched == null && p.DayLabel.Length > 0)
            {
                p.Sched = cfg.Find(p.DayLabel);
                if (p.Sched == null)
                {
                    int sp = p.DayLabel.IndexOf(' ');
                    if (sp > 0) p.Sched = cfg.Find(p.DayLabel.Substring(0, sp));
                }
            }
            if (gs == null && p.Sched == null) p.Sched = cfg.ForDate(date);
            string dayType;
            List<string> custom;
            if (gs != null) { }
            else if (p.Sched != null && cfg.DayTypes.TryGetValue(date.ToString("yyyy-MM-dd"), out dayType) && cfg.Variants.TryGetValue(dayType, out custom))
                p.Sched = UserTimes(cfg, p.Sched, custom);
            else if (p.Sched != null && snap != null) p.Sched = VariantTimes(snap, p.Sched, date);
            if (p.Sched == null || snap == null) return p;
            List<Bell> entries = new List<Bell>(p.Sched.Entries);
            entries.Sort(delegate(Bell a, Bell b) { return a.Start.CompareTo(b.Start); });
            foreach (Bell b in entries)
            {
                Slot s = new Slot();
                s.B = b;
                string key = b.Key;
                bool none;
                RosterItem pick = ClassFor(cfg, snap, term, p.Sched.Name, b, p.DayKey, out none);
                bool numeric = !none && key.Length > 0 && char.IsDigit(key[0]);
                if (pick != null)
                {
                    s.R = pick;
                    s.C = CourseOf(snap, pick, term);
                    s.IsClass = true;
                    s.Title = pick.Course;
                }
                else if (numeric || none)
                {
                    s.Free = true;
                    s.Title = none ? "Free period" : "Period " + b.Label;
                }
                else s.Title = b.Label;
                p.Slots.Add(s);
            }
            return p;
        }

        // "class" (inside a block), "between", "before", "after" or "none"
        public static string Phase(DayPlan p, TimeSpan now, out int cur, out int next)
        {
            cur = -1; next = -1;
            if (p == null || !p.School || p.Slots.Count == 0) return "none";
            for (int i = 0; i < p.Slots.Count; i++)
            {
                Bell b = p.Slots[i].B;
                if (now >= b.Start && now < b.End) { cur = i; break; }
            }
            for (int i = 0; i < p.Slots.Count; i++)
            {
                if (p.Slots[i].B.Start > now && i != cur) { next = i; break; }
            }
            if (cur >= 0) return "class";
            if (next < 0) return "after";
            return now < p.Slots[0].B.Start ? "before" : "between";
        }

        public static string StateKey(DayPlan p, TimeSpan now)
        {
            int cur, next;
            string ph = Phase(p, now, out cur, out next);
            return (p == null ? "" : p.Date.ToString("yyyyMMdd")) + ph + cur + "/" + next;
        }

        public static string Span(TimeSpan t)
        {
            if (t < TimeSpan.Zero) t = TimeSpan.Zero;
            int mins = (int)Math.Ceiling(t.TotalMinutes);
            if (mins >= 60) return (mins / 60) + " h " + (mins % 60 == 0 ? "" : (mins % 60) + " min");
            return mins + " min";
        }

        public static string Countdown(TimeSpan t)
        {
            if (t < TimeSpan.Zero) t = TimeSpan.Zero;
            int total = (int)Math.Ceiling(t.TotalSeconds);
            int h = total / 3600, m = (total % 3600) / 60, s = total % 60;
            if (h > 0) return h + ":" + m.ToString("00") + ":" + s.ToString("00");
            return m + ":" + s.ToString("00");
        }

        public static int ClassesLeft(DayPlan p, TimeSpan now)
        {
            if (p == null) return 0;
            int n = 0;
            foreach (Slot s in p.Slots) if (s.IsClass && s.B.End > now) n++;
            return n;
        }
    }
}
