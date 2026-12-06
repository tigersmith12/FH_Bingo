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
