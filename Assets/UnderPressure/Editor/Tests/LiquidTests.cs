using NUnit.Framework;

namespace UnderPressure.Tests
{
    /// <summary>The liquid rules: how merges mix, and what outlets pay or charge.</summary>
    public class LiquidTests
    {
        [SetUp] public void SetUp() => TestConfig.Use();
        [TearDown] public void TearDown() => TestConfig.Restore();

        static LiquidGrade L(string name)
        {
            int id = LiquidGrade.Find(name);
            Assert.That(id, Is.GreaterThan(0), $"no liquid called {name} in the GameConfig asset");
            return new LiquidGrade { liquidId = id, water = name.Contains("WATER") };
        }

        static void Mixes(string a, string b, string expect)
        {
            Assert.That(LiquidGrade.Mix(L(a), L(b)).Name, Is.EqualTo(expect), $"{a} + {b}");
            Assert.That(LiquidGrade.Mix(L(b), L(a)).Name, Is.EqualTo(expect), $"{b} + {a} (either way round)");
        }

        // one liquid between them: the one in the middle
        [Test] public void OddGap_GivesTheMiddle() => Mixes("TOXIC SLIME", "DIRTY WATER", "SLIME");
        // three between them: the middle one
        [Test] public void ThreeBetween_GivesTheMiddle() => Mixes("TOXIC SLIME", "FILTERED WATER", "DIRTY WATER");
        // an even number between (two): the dirtier of the two middle ones
        [Test] public void EvenGap_GivesTheDirtierMiddle() => Mixes("TOXIC SLIME", "WATER", "SLIME");
        // neighbours (none between): the dirtier one
        [Test] public void Neighbours_GiveTheDirtier() => Mixes("WATER", "DIRTY WATER", "DIRTY WATER");
        // a filter's two outlets merged give back what went in
        [Test] public void FilterOutputsMerged_GiveTheInput() => Mixes("FILTERED WATER", "DIRTY WATER", "WATER");
        [Test] public void SameLiquid_StaysTheSame() => Mixes("SLIME", "SLIME", "SLIME");
        // no link between the ??? world and water: the dirtier one
        [Test] public void Unlinked_GivesTheDirtier() => Mixes("???", "WATER", "???");

        [Test]
        public void Mix_KeepsTheMostFilterPasses()
        {
            var a = L("TOXIC SLIME"); a.passes = 3;
            var b = L("DIRTY WATER"); b.passes = 1;
            Assert.That(LiquidGrade.Mix(a, b).passes, Is.EqualTo(3));
        }

        static void Rate(string name, float expect) => Assert.That(L(name).OutletRate, Is.EqualTo(expect).Within(1e-4f), name);

        [Test] public void Outlet_WaterIsFree() => Rate("WATER", 0f);
        [Test] public void Outlet_FilteredPaysOne() => Rate("FILTERED WATER", 1f);
        [Test] public void Outlet_CleanerDoubles() { Rate("PURE WATER", 2f); Rate("DEIONIZED WATER", 4f); }
        [Test] public void Outlet_DirtyCostsHalf() => Rate("DIRTY WATER", -0.5f);
        [Test] public void Outlet_DirtierDoubles() { Rate("SLIME", -1f); Rate("TOXIC SLIME", -2f); }

        [Test]
        public void Outlet_TuneUpPaysMoreAndChargesLess()
        {
            UnityEngine.PlayerPrefs.SetInt("up_own_" + Items.OutletTuneUp, 1);
            Rate("FILTERED WATER", 1.25f);
            Rate("DIRTY WATER", -0.375f);
        }
    }
}
