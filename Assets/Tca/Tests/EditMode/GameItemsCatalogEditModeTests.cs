using System;
using System.Collections.Generic;
using System.Reflection;
using NUnit.Framework;

public class GameItemsCatalogEditModeTests
{
    private void InvokeVerifier(string methodName)
    {
        Type verifierType = Type.GetType("GameItemsCatalogVerifier, Assembly-CSharp-Editor");
        Assert.IsNotNull(verifierType, "GameItemsCatalogVerifier type not found in Assembly-CSharp-Editor.");

        MethodInfo method = verifierType.GetMethod(methodName, BindingFlags.Public | BindingFlags.Static);
        Assert.IsNotNull(method, $"Method '{methodName}' not found on GameItemsCatalogVerifier.");

        List<string> report = new List<string>();
        List<string> errors = new List<string>();
        bool passed = (bool)method.Invoke(null, new object[] { report, errors });

        Assert.IsTrue(passed, $"{methodName} failed ({errors.Count} error(s)):\n" + string.Join("\n", errors));
    }

    [Test]
    public void Test01_MeleeWeapons_SwordsHammersSpearsDaggers()
    {
        InvokeVerifier("VerifyMeleeWeapons");
    }

    [Test]
    public void Test02_Tools_AxesPickaxesShovelsTorches()
    {
        InvokeVerifier("VerifyTools");
    }

    [Test]
    public void Test03_Armor_HelmetsChestsPantsBoots()
    {
        InvokeVerifier("VerifyArmor");
    }

    [Test]
    public void Test04_FoodAndHealing_RestoresStats()
    {
        InvokeVerifier("VerifyFoodAndHealing");
    }

    [Test]
    public void Test05_StationsChestsAndWoodStructures()
    {
        InvokeVerifier("VerifyStationsChestsAndStructures");
    }

    [Test]
    public void Test06_ResourcesMineralsAndQuestItems()
    {
        InvokeVerifier("VerifyResourcesMineralsAndQuestItems");
    }

    [Test]
    public void Test07_BowsArrowsAndAllCraftingRecipes()
    {
        InvokeVerifier("VerifyBowsArrowsAndRecipes");
    }

    [Test]
    public void Test08_MobsBossesShrinesAndFiveGemGuardians()
    {
        InvokeVerifier("VerifyMobsBossesAndShrines");
    }

    [Test]
    public void Test09_BuildReadiness_ScenesShadersAndTraders()
    {
        InvokeVerifier("VerifyBuildReadinessAndTraders");
    }
}
