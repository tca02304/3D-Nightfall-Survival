using System;
using System.Collections.Generic;
using System.Reflection;
using NUnit.Framework;

public class GameIntegrityEditModeTests
{
    [Test]
    public void GameIntegrity_AllAssetsAndSceneAreValid()
    {
        Type validatorType = Type.GetType("GameIntegrityValidator, Assembly-CSharp-Editor");
        Assert.IsNotNull(validatorType, "GameIntegrityValidator type not found in Assembly-CSharp-Editor.");

        MethodInfo method = validatorType.GetMethod("RunAllChecks", BindingFlags.Public | BindingFlags.Static);
        Assert.IsNotNull(method, "RunAllChecks method not found.");

        List<string> errors = new List<string>();
        List<string> warnings = new List<string>();
        bool passed = (bool)method.Invoke(null, new object[] { errors, warnings });

        Assert.IsTrue(passed, "Integrity errors found:\n" + string.Join("\n", errors));
    }
}
