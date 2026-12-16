using System;
using System.Collections.Generic;
using System.Reflection;
using NUnit.Framework;

public class PowerupStatsEditModeTests
{
    [Test]
    public void PowerupStats_All25PowerupsApplyCorrectStats()
    {
        Type verifierType = Type.GetType("PowerupStatsVerifier, Assembly-CSharp-Editor");
        Assert.IsNotNull(verifierType, "PowerupStatsVerifier type not found in Assembly-CSharp-Editor.");

        MethodInfo method = verifierType.GetMethod("RunAllPowerupChecks", BindingFlags.Public | BindingFlags.Static);
        Assert.IsNotNull(method, "RunAllPowerupChecks method not found.");

        List<string> report = new List<string>();
        List<string> errors = new List<string>();
        bool passed = (bool)method.Invoke(null, new object[] { report, errors });

        Assert.IsTrue(passed, "Powerup verification failed:\n" + string.Join("\n", errors));
    }
}
