using System; using System.Linq; using Lumina; using Lumina.Excel.Sheets;
var gd = new GameData(@"C:\Program Files (x86)\SquareEnix\FINAL FANTASY XIV - A Realm Reborn\game\sqpack");
var items = gd.GetExcelSheet<Item>()!;
string N(Item i) => i.Name.ExtractText();
var mode = args.Length > 0 ? args[0] : "shops";
if (mode == "shops") {
  var currencies = items.Where(i => { var n = N(i); return n.Contains("Bozjan") || n.Contains("Zadnor") || n.Contains("Memory of the Dying") || n.Contains("Proof of Mettle") || n.Contains("Raw Emotion"); }).ToList();
  foreach (var c in currencies) Console.WriteLine($"CUR {c.RowId} {N(c)}");
  var ids = currencies.Select(c => c.RowId).ToHashSet();
  foreach (var s in gd.GetExcelSheet<SpecialShop>()!) {
    var hits = s.Item.Where(e => e.ItemCosts.Any(c => ids.Contains(c.ItemCost.RowId))).ToList();
    if (hits.Count == 0) continue;
    Console.WriteLine($"SHOP {s.RowId} {s.Name.ExtractText()}");
    foreach (var e in hits) {
      var r = e.ReceiveItems.Where(x => x.Item.RowId != 0).Select(x => $"{x.Item.RowId}:{N(x.Item.Value)} x{x.ReceiveCount} [cat {x.Item.Value.ItemUICategory.RowId} act {x.Item.Value.ItemAction.RowId}]");
      var c = e.ItemCosts.Where(x => x.ItemCost.RowId != 0).Select(x => $"{x.CurrencyCost} {N(x.ItemCost.Value)}");
      Console.WriteLine($"   {string.Join(" + ", r)}  <=  {string.Join(" + ", c)}  q{e.Quest.RowId}");
    }
  }
}
if (mode == "find") foreach (var i in items.Where(i => N(i).Contains(args[1], StringComparison.OrdinalIgnoreCase))) Console.WriteLine($"{i.RowId} {N(i)} ilvl {i.LevelItem.RowId} cat {i.ItemUICategory.RowId} {i.ItemUICategory.Value.Name.ExtractText()} act {i.ItemAction.RowId} job {i.ClassJobCategory.Value.Name.ExtractText()}");
if (mode == "quest") foreach (var q in gd.GetExcelSheet<Quest>()!.Where(q => args.Skip(1).Any(a => q.Name.ExtractText().Equals(a, StringComparison.OrdinalIgnoreCase)))) Console.WriteLine($"{q.RowId} {q.Name.ExtractText()} lv {q.ClassJobLevel[0]} repeat {q.IsRepeatable} prev {string.Join(",", q.PreviousQuest.Select(p => p.RowId))} journal {q.JournalGenre.Value.Name.ExtractText()}");
if (mode == "questlike") foreach (var q in gd.GetExcelSheet<Quest>()!.Where(q => q.JournalGenre.Value.Name.ExtractText().Contains(args[1], StringComparison.OrdinalIgnoreCase))) Console.WriteLine($"{q.RowId} {q.Name.ExtractText()} lv {q.ClassJobLevel[0]} repeat {q.IsRepeatable} prev {string.Join(",", q.PreviousQuest.Where(p=>p.RowId!=0).Select(p => p.RowId))} genre {q.JournalGenre.Value.Name.ExtractText()}");
if (mode == "terr") foreach (var t in gd.GetExcelSheet<TerritoryType>()!.Where(t => t.PlaceName.Value.Name.ExtractText().Contains(args[1], StringComparison.OrdinalIgnoreCase) || t.ContentFinderCondition.Value.Name.ExtractText().Contains(args[1], StringComparison.OrdinalIgnoreCase))) Console.WriteLine($"{t.RowId} {t.PlaceName.Value.Name.ExtractText()} cfc {t.ContentFinderCondition.RowId} {t.ContentFinderCondition.Value.Name.ExtractText()} intended {t.TerritoryIntendedUse.RowId}");
if (mode == "ce") foreach (var d in gd.GetExcelSheet<DynamicEvent>()!.Where(d => d.Name.ExtractText() != "")) Console.WriteLine($"{d.RowId} {d.Name.ExtractText()} type {d.EventType.RowId} max {d.MaxParticipants} single {d.SingleBattle.RowId} quest {d.Quest.RowId}");
if (mode == "lost") foreach (var m in gd.GetExcelSheet<MYCTemporaryItem>()!.Where(m => m.Action.RowId != 0)) Console.WriteLine($"{m.RowId} {m.Action.Value.Name.ExtractText()} cat {m.Category.RowId} type {m.Type} max {m.Max} weight {m.Weight}");
if (mode == "title") foreach (var t in gd.GetExcelSheet<Title>()!.Where(t => args.Skip(1).Any(a => t.Masculine.ExtractText().Contains(a)))) Console.WriteLine($"{t.RowId} {t.Masculine.ExtractText()}");
if (mode == "ach") foreach (var a in gd.GetExcelSheet<Achievement>()!.Where(a => a.AchievementCategory.Value.Name.ExtractText().Contains(args[1]) || a.Name.ExtractText().Contains(args[1]))) Console.WriteLine($"{a.RowId} {a.Name.ExtractText()} [{a.AchievementCategory.Value.Name.ExtractText()}] title {a.Title.RowId} item {a.Item.RowId}: {a.Description.ExtractText()}");
if (mode == "qid") foreach (var a in args.Skip(1)) { var q = gd.GetExcelSheet<Quest>()!.GetRow(uint.Parse(a)); Console.WriteLine($"{q.RowId} {q.Name.ExtractText()} genre {q.JournalGenre.Value.Name.ExtractText()} prev {string.Join(",", q.PreviousQuest.Where(p=>p.RowId!=0).Select(p => p.RowId))}"); }
if (mode == "iid") foreach (var a in args.Skip(1)) { var i = items.GetRow(uint.Parse(a)); Console.WriteLine($"{i.RowId} {N(i)} cat {i.ItemUICategory.Value.Name.ExtractText()} act {i.ItemAction.RowId}"); }
if (mode == "uld") foreach (var a in args.Skip(1)) Console.WriteLine($"{a}: {gd.FileExists($"ui/uld/{a}.uld")}");
if (mode == "achid") foreach (var a in gd.GetExcelSheet<Achievement>()!.Where(a => a.RowId >= uint.Parse(args[1]) && a.RowId <= uint.Parse(args[2]))) Console.WriteLine($"{a.RowId} {a.Name.ExtractText()} [{a.AchievementCategory.Value.Name.ExtractText()}] title {a.Title.RowId} item {a.Item.RowId}: {a.Description.ExtractText()}");
