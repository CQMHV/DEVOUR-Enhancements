using Devour.Enhancements;

int count = 0;
void Check(bool valid, string name)
{
    if (!valid) throw new Exception(name);
    count++;
}
Check(Supplies.Battery(40, 36, 0, true) == 40 && Supplies.Battery(40, 36, .5f, true) == 38 &&
    Supplies.Battery(40, 45, 0, true) == 45 && Supplies.Battery(40, 36, 0, false) == 36, "drain only");
Check(Supplies.CanStack("SurvivalHay", "SurvivalHay", 0, 2) &&
    !Supplies.CanStack("SurvivalHay", "SurvivalHay", 1, 2) &&
    Supplies.CanStack("SurvivalFirstAid", "SurvivalFirstAid", 500, Supplies.Unlimited) &&
    !Supplies.CanStack("SurvivalGoat", "SurvivalGoat", 0, Supplies.Unlimited) &&
    !Supplies.CanStack("SurvivalHay", "SurvivalBone", 0, 2), "stack limits and identity");
Check(Supplies.ReturnExtra(1, 1, "hay", "hay", true) &&
    Supplies.ReturnExtra(2, 5, "kit", "hay", true) &&
    Supplies.ReturnExtra(100, Supplies.Unlimited, "", "hay", false) &&
    !Supplies.ReturnExtra(4, 5, "", "hay", true) &&
    !Supplies.ReturnExtra(0, 1, "", "hay", false), "return excess on cap, swap, down or disconnect");
var pickup = new SupplyFrame(SupplyFrame.Pickup, 22, 33, Supplies.Unlimited, false);
var bytes = pickup.Encode();
Check(SupplyFrame.TryRead(bytes, out var received) && received == pickup, "stack request roundtrip");
Check(!SupplyFrame.TryRead(bytes.AsSpan(1), out _) &&
    !SupplyFrame.TryRead((pickup with { Player = 0 }).Encode(), out _) &&
    !SupplyFrame.TryRead((pickup with { Limit = 22 }).Encode(), out _) &&
    !SupplyFrame.TryRead((pickup with { Action = 4 }).Encode(), out _), "invalid frame");
var hold = new Supplies.Hold();
for (int i = 0; i < 16; i++) Check(!hold.Advance(10, i / 4f), "hold duration");
Check(!hold.Advance(11, 4) && !hold.Advance(11, 6) && hold.Progress == 0, "changed kit or lost heartbeat");
for (int i = 1; i <= 16; i++) Check(hold.Advance(11, 6 + i / 4f) == (i == 16), "one rescue");
Check(!hold.Advance(11, 10.1f) && !hold.Advance(0, 11), "no duplicate");
Console.WriteLine($"PASS: {count} checks");
