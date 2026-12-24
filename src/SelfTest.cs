namespace DeskZones;

static class SelfTest
{
    public static void Run(string root)
    {
        var log = Path.Combine(root, "results.txt");
        void Verify(bool test, string name) { if (!test) throw new Exception(name); File.AppendAllText(log, "PASS " + name + Environment.NewLine); }
        try
        {
            var profileRoot=Path.Combine(root,"Profiles");
            var current=Path.Combine(profileRoot,"DeskZones");
            var legacy=Path.Combine(profileRoot,Paths.LegacyHome);
            Verify(Paths.ProfileHome(profileRoot)==current,"fresh install uses DeskZones profile");
            Directory.CreateDirectory(legacy);
            using (var prior=new SqliteConnection(new SqliteConnectionStringBuilder {
                DataSource=Path.Combine(legacy,Paths.LegacyDatabase),Pooling=false }.ToString()))
            {
                prior.Open();
                using var seed=prior.CreateCommand();
                seed.CommandText="""
                    CREATE TABLE state(k TEXT PRIMARY KEY, v TEXT NOT NULL);
                    INSERT INTO state VALUES ('prefs','{"TitleSize":19}'),('layout','{"Zones":[{"Name":"旧分区"}]}');
                    CREATE TABLE journal(id TEXT PRIMARY KEY, entry TEXT NOT NULL);
                    INSERT INTO journal VALUES ('existing','{"Text":"升级前的待办"}');
                    """;
                seed.ExecuteNonQuery();
            }
            var upgraded=new Store(Paths.ProfileHome(profileRoot));
            using (var db=upgraded.Open())
            using (var notes=Store.Query(db,"SELECT count(*) FROM journal WHERE id='existing'"))
                Verify(upgraded.Load<Prefs>("prefs")?.TitleSize==19 && upgraded.Load<Layout>("layout")?.Zones.Single().Name=="旧分区" &&
                    (long)notes.ExecuteScalar()! == 1 && !Directory.Exists(current),"upgrade retains layout, settings and journal in original profile");
            new Store(current).Save("prefs",new Prefs { TitleSize=17 });
            Verify(File.Exists(Path.Combine(current,"deskzones.db")) && new Store(Paths.ProfileHome(profileRoot)).Load<Prefs>("prefs")?.TitleSize==17 &&
                upgraded.Load<Prefs>("prefs")?.TitleSize==19,"existing DeskZones profile takes priority without overwriting legacy data");
            var p = Program.Sample(root); var s = new Store(p.Home); var a = new Archive(s, p); a.Recover();
            string dest = Path.Combine(root, "Archive"); var pref = new Prefs { Target = dest };
            var names = new[] { "年度回顾.pptx", "会议记录.docx", "预算表.xlsx", "湖畔.jpg", "主海报.png", "图标包.zip", "报价单.pdf", "项目清单.docx" };
            string Src(string name) => Path.Combine(p.Desktop, name);
            foreach (var f in names) File.WriteAllText(Src(f), f);
            var other = Path.Combine(dest, "文档", "报价单.pdf");
            Directory.CreateDirectory(Path.GetDirectoryName(other)!); File.WriteAllText(other, "old");
            List<Entry> Scan() => Entry.Read(p.Desktop, "个人桌面", false);
            pref.Fixed.Add(Entry.Identity(Src(names[^1])));
            s.Save("prefs", pref); Verify(s.Load<Prefs>("prefs")!.Fixed.Count == 1, "preferences persisted");
            var plan = a.Suggest(Scan(), pref);
            File.AppendAllLines(log, plan.Rows.Select(l => l.File + " " + l.Error));
            Verify(Scan().Count == 8 && plan.Rows.Count(l => l.Valid) == 6, "8 preview, 2 excluded, 0 moved");
            Verify(Scan().Any(i => i.Rank("ysb", pref) >= 0 && i.Name == "预算表.xlsx"), "pinyin");
            var manual = plan.Rows.Single(l => l.File == names[2]);
            manual.Manual = true; manual.Sub = "溪岸项目"; manual.Note = "手动指定";
            var untick = plan.Rows.First(l => l.Valid && !l.Manual); untick.Selected = false;
            pref.Rules.Add(new("预算", "", 0, "其他", 20)); pref.Revision++;
            plan = a.Suggest(Scan(), pref, plan);
            Verify(plan.Rows.Single(l => l.File == names[2]).Sub == "溪岸项目" && !plan.Rows.Single(l => l.Src == untick.Src).Selected, "manual destination and selection survive rule changes");
            plan.Rows.Single(l => l.Src == untick.Src).Selected = true;
            var ops = a.Execute(plan, pref); File.AppendAllLines(log, ops.Select(o => o.State + " " + o.Reason));
            Verify(Scan().Count == 2 && ops.Count(o => o.State == "moved") == 6 && File.ReadAllText(other) == "old", "6 moved without overwrite");
            Verify(a.Execute(plan, pref).Count == 6 && a.History().Count == 1, "duplicate confirm");
            a = new Archive(new Store(p.Home), p); a.Recover(); var batch = a.History().Single();
            Verify(a.Omissions(batch.Id).Count == 2 && a.Omissions(batch.Id).Any(x => x.Reason == "已固定"), "exclusions after restart");
            var hit = a.RecentFiles().Single(e => e.Name == names[2]);
            Verify(hit.Path == Path.Combine(dest, "溪岸项目", names[2]) && hit.ArchiveItem!.Matches(hit.Path), "searchable archive at chosen destination");
            Verify(a.Reverse(batch, pref).Rows.All(l => !l.Selected), "batch defaults to none");
            var undo = a.Reverse(batch, pref, hit.ArchiveItem!.OpId);
            Verify(undo.Rows.Count == 1 && undo.Rows.Single().Selected, "single restore only selects target");
            a.Execute(undo, pref); Verify(Scan().Count == 3 && File.ReadAllText(Src(names[2])) == names[2], "undo one after reopen");
            Verify(a.RecentFiles().Count == 5 && !a.RecentFiles().Any(e => e.Name == names[2]), "restore removed from archive scope");
            var remaining = a.Reverse(batch, pref); foreach (var l in remaining.Rows) l.Selected = true;
            a.Execute(remaining, pref); Verify(names.All(n => File.ReadAllText(Src(n)) == n), "restore remaining five");
            var race = a.Suggest(Scan(), pref);
            var conflict = race.Rows.First(l => l.Valid); File.WriteAllText(conflict.Dst, "collision");
            var changed = race.Rows.Last(l => l.Valid); File.AppendAllText(changed.Src, "changed");
            var result = a.Execute(race, pref);
            Verify(result.Count(o => o.State == "skipped") == 2 && File.ReadAllText(conflict.Dst) == "collision" && File.Exists(changed.Src), "post-preview conflict and source change");
            var done = result.First(o => o.State == "moved");
            s.Run("UPDATE ops SET status='intent' WHERE id=@p0", done.Id); a.Recover();
            Verify(a.Ops(race.Id).Any(o => o.Id == done.Id && o.State == "moved"), "interrupted result reconciled");
            Verify(!Guard.Relative(@"..\invalid") && !Guard.Relative(@"C:\invalid") && !Guard.Relative("AUX"), "unsafe targets");
            var stale = a.Suggest(Scan(), pref); pref.Revision++;
            bool rejected = false; try { a.Execute(stale, pref); } catch (IOException) { rejected = true; }
            Verify(rejected, "stale revision refused");
            var resume = a.History().First(b => b.Id == race.Id);
            var undoRace = a.Reverse(resume, pref); foreach (var l in undoRace.Rows) l.Selected = true;
            var blocked = undoRace.Rows.First(x => x.Valid); File.WriteAllText(blocked.Dst, "other");
            var after = a.Execute(undoRace, pref);
            Verify(after.Any(o => o.State == "skipped") && File.ReadAllText(blocked.Dst) == "other" && File.Exists(blocked.Src), "undo refuses new same-name file");
            File.WriteAllText(Src("溪岸资料.txt"), "test");
            pref.Rules.Add(new Rule("溪岸", "", 0, "项目", 10));
            pref.Rules.Add(new Rule("溪岸", "", 0, "合同", 10));
            var amb = a.Suggest(Scan(), pref); Verify(!amb.Rows.Single(l => l.File == "溪岸资料.txt").Valid, "equal priority conflict");
            pref.Rules.RemoveAt(pref.Rules.Count - 1);
            var stop = a.Suggest(Scan(), pref);
            Verify(stop.Rows.Single(l => l.File == "溪岸资料.txt").Sub == "项目", "project overrides extension");
            var stopped = a.Execute(stop, pref, new CancellationToken(true));
            Verify(stopped.All(o => o.State == "stopped" && File.Exists(o.Src)), "cancel remaining");
            using var held = new FileStream(Src("溪岸资料.txt"), FileMode.Open, FileAccess.ReadWrite, FileShare.None);
            Verify(!a.Suggest(Scan(), pref).Rows.Single(l => l.File == "溪岸资料.txt").Valid, "busy file excluded");
            var staleHit = a.RecentFiles().First(e => File.Exists(e.Path));
            File.Move(staleHit.Path, staleHit.Path + ".old"); File.WriteAllText(staleHit.Path, "unrelated");
            Verify(!staleHit.ArchiveItem!.Matches(staleHit.Path), "same-name replacement not treated as original");
            s.Run("UPDATE batches SET t=0"); Verify(a.RecentFiles().Count == 0, "30 day cutoff");
            a.Recover(); Verify(a.Omissions(batch.Id).Count == 0 && File.Exists(staleHit.Path), "ledger expiry keeps files");
            File.AppendAllText(log, "OK");
        }
        catch (Exception e) { File.AppendAllText(log, e.ToString()); Environment.ExitCode = 1; }
    }
}

