using FH_Bingo;

static void Check(bool condition, string message)
{
    if (!condition) throw new Exception(message);
}

var fish = new List<FishAsset>();
for (int i = 1; i <= 3; i++)
{
    var variants = new List<FishSizeVariant>();
    for (int size = 0; size < 4; size++)
        variants.Add(new FishSizeVariant(size, $"{i}_{size}.png"));
    fish.Add(new FishAsset(i, $"Fish {i}", "", $"{i}.png", variants));
}

var first = CardGenerator.GenerateCard(3, fish, 123, true);
var again = CardGenerator.GenerateCard(3, fish, 123, true);
var objectives = first.Cells.Where(c => !c.IsFree).ToList();
Check(objectives.Count == 8, "3x3 should have eight objectives");
Check(objectives.Select(c => (c.GameId, c.SizeRequirement)).Distinct().Count() == 8,
    "Fish-size pairs must not repeat");
Check(objectives.GroupBy(c => c.GameId).Any(g => g.Count() > 1),
    "A fish can occur at different sizes");
Check(first.Cells.Select(c => (c.GameId, c.SizeRequirement, c.TexturePath))
    .SequenceEqual(again.Cells.Select(c => (c.GameId, c.SizeRequirement, c.TexturePath))),
    "The same seed and pool must generate the same card");
Check(objectives.All(c => c.TexturePath.EndsWith(".png") && c.SizeRequirement != "Trophy"),
    "Only provided variants may be chosen");
var marked = CardGenerator.ToggleCell(first, 0);
Check(marked.Cells[0].SizeRequirement == first.Cells[0].SizeRequirement,
    "Marking must preserve the size requirement");
Check(CardGenerator.ClearMarks(marked).Cells[0].SizeRequirement == first.Cells[0].SizeRequirement,
    "Clearing must preserve the size requirement");
try
{
    CardGenerator.GenerateCard(4, fish, 123, true);
    throw new Exception("A card without enough unique pairs should fail");
}
catch (ArgumentException) { }

var enoughFish = Enumerable.Range(1, 8)
    .Select(i => new FishAsset(i, $"Fish {i}", "", $"{i}.png"))
    .ToList();
var normal = CardGenerator.GenerateCard(3, enoughFish, 123);
Check(normal.Cells.Where(c => !c.IsFree).Select(c => c.GameId).Distinct().Count() == 8,
    "Normal cards must not repeat fish");
Check(normal.Cells.All(c => c.IsFree || c.SizeRequirement == ""), "Normal cards have no size requirement");
Console.WriteLine("Mod card tests passed.");

var temp = Path.Combine(Path.GetTempPath(), "fh-bingo-language-test-" + Guid.NewGuid());
try
{
    string root = Path.Combine(temp, "Localization");
    string english = Path.Combine(root, "English");
    string russian = Path.Combine(root, "Russian");
    Directory.CreateDirectory(english);
    Directory.CreateDirectory(russian);
    File.WriteAllText(Path.Combine(english, "fishLang.txt"), "[FISHES]\n1_Name=Example\n");
    File.WriteAllText(Path.Combine(russian, "fishLang.txt"), "[FISHES]\n1_Name=Рыба\n");
    File.WriteAllText(Path.Combine(russian, "_LANGINFO.xml"), "<langinfo><lang full=\"Русский\" /></langinfo>");
    File.WriteAllText(Path.Combine(russian, "InterfaceLang.txt"), "[INTERFACE]\nsettings=Настройки\n[OTHER]\nsettings=Wrong\n");
    File.WriteAllText(Path.Combine(russian, "maps.txt"), "[MAP_NAMES]\n1_Name=Озеро\n");
    var languages = GameLocalization.Discover(temp);
    Check(languages.Count == 2 && languages.Any(l => l.Folder == "Russian" && l.DisplayName == "Русский"), "Discover installed languages and metadata");
    Check(GameLocalization.LoadInterface(temp, "Russian")["settings"] == "Настройки", "Load indexed interface strings in selected language");
    Check(GameLocalization.LoadInterface(temp, "../Russian").Count == 0, "Reject undiscovered language paths");
    Check(GameFishAssets.LoadFromStreamingAssets(temp, "Russian", out _).Single().Name == "Рыба", "Load selected fish language");
    Check(GameFishAssets.LoadMapNamesFromStreamingAssets(temp, "Russian", out _)[1] == "Озеро", "Load selected map language");
    Console.WriteLine("Localization tests passed.");
}
finally { if (Directory.Exists(temp)) Directory.Delete(temp, true); }
