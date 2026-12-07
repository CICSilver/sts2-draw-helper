using System.Reflection;
using System.Runtime.Loader;
using System.Text.Json;
using Godot;
using HarmonyLib;
using MapDrawHelper;
using MapDrawHelper.Core;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Modding;
using MegaCrit.Sts2.Core.Multiplayer.Serialization;

namespace MapDrawHelper.Tests;

internal static class Program
{
    private static int Main(string[] args)
    {
        RegisterAssemblyResolver();

        bool checkDist = args.Contains("--verify-dist", StringComparer.OrdinalIgnoreCase);

        var tests = new List<(string Name, Action Body)>
        {
            ("LazyBrush_BeginAndDeadzoneSuppressesJitter", LazyBrush_BeginAndDeadzoneSuppressesJitter),
            ("LazyBrush_IdempotentOnDuplicateSameFrameInput", LazyBrush_IdempotentOnDuplicateSameFrameInput),
            ("LazyBrush_TautPullMaintainsExactRadius", LazyBrush_TautPullMaintainsExactRadius),
            ("LazyBrush_JitteredArcIsSignificantlySmootherAndLighter", LazyBrush_JitteredArcIsSignificantlySmootherAndLighter),
            ("LazyBrush_MinEmitDistanceThrottlingAndEndStrokeNoTail", LazyBrush_MinEmitDistanceThrottlingAndEndStrokeNoTail),
            ("LazyBrush_NonFiniteInputSafelyIgnored", LazyBrush_NonFiniteInputSafelyIgnored),
            ("Presets_RadiusAndCyclingOrder", Presets_RadiusAndCyclingOrder),
            ("Settings_SaveLoadRoundtripAndCorruptJsonFallback", Settings_SaveLoadRoundtripAndCorruptJsonFallback),
            ("Harmony_AllPatchTargetsResolveInSts2Dll", Harmony_AllPatchTargetsResolveInSts2Dll),
            ("ClientOnlyContract_NoModelsNoNetMessagesNoGodotSubclasses", ClientOnlyContract_NoModelsNoNetMessagesNoGodotSubclasses),
            ("Artifacts_ManifestAndCleanReleasePackage", () => Artifacts_ManifestAndCleanReleasePackage(checkDist))
        };

        int passed = 0;
        int failed = 0;

        foreach (var (name, body) in tests)
        {
            try
            {
                body();
                Console.WriteLine($"[PASS] {name}");
                passed++;
            }
            catch (Exception ex)
            {
                Console.Error.WriteLine($"[FAIL] {name}: {ex}");
                failed++;
            }
        }

        Console.WriteLine($"Summary: {passed} passed, {failed} failed, {tests.Count} total.");
        return failed == 0 ? 0 : 1;
    }

    private static string GetMetadata(string key, string fallback)
    {
        var attrs = typeof(Program).Assembly.GetCustomAttributes<AssemblyMetadataAttribute>();
        string? value = attrs.FirstOrDefault(a => a.Key == key)?.Value;
        return string.IsNullOrWhiteSpace(value) ? fallback : value;
    }

    private static void RegisterAssemblyResolver()
    {
        string gameDir = GetMetadata("Sts2GameDir",
            System.Environment.GetEnvironmentVariable("STS2_GAME_DIR")
            ?? @"E:\SteamLibrary\steamapps\common\Slay the Spire 2\data_sts2_windows_x86_64");

        AssemblyLoadContext.Default.Resolving += (ctx, name) =>
        {
            if (string.IsNullOrWhiteSpace(name.Name))
            {
                return null;
            }

            string candidate = Path.Combine(gameDir, name.Name + ".dll");
            return File.Exists(candidate) ? ctx.LoadFromAssemblyPath(candidate) : null;
        };
    }

    private static void Assert(bool condition, string message)
    {
        if (!condition)
        {
            throw new InvalidOperationException(message);
        }
    }

    private static void AssertNear(float actual, float expected, float tolerance, string message)
    {
        if (MathF.Abs(actual - expected) > tolerance || !float.IsFinite(actual))
        {
            throw new InvalidOperationException($"{message} (expected={expected}, actual={actual}, tol={tolerance})");
        }
    }

    private static void LazyBrush_BeginAndDeadzoneSuppressesJitter()
    {
        var engine = new LazyBrushEngine(radius: 20f, minEmitDistance: 3.5f);
        var start = new Vec2(100f, 200f);
        engine.BeginStroke(start);

        Assert(engine.IsActive, "Engine must be active after BeginStroke.");
        Assert(engine.PenPosition == start, "Initial PenPosition must equal start.");

        var rng = new Random(42);
        for (int i = 0; i < 200; i++)
        {
            float angle = (float)(rng.NextDouble() * Math.PI * 2.0);
            float r = (float)(rng.NextDouble() * 19.5);
            var jittered = start + new Vec2(MathF.Cos(angle) * r, MathF.Sin(angle) * r);
            LazyBrushStep step = engine.UpdateCursor(jittered);

            Assert(!step.ShouldEmit, $"Jitter inside radius must not emit (iter {i}, dist={r}).");
            Assert(!step.IsTaut, $"Jitter inside radius must not be taut (iter {i}).");
            Assert(engine.PenPosition == start, "PenPosition must stay completely still inside deadzone.");
        }
    }

    private static void LazyBrush_IdempotentOnDuplicateSameFrameInput()
    {
        var engine = new LazyBrushEngine(radius: 20f, minEmitDistance: 3.5f);
        engine.BeginStroke(new Vec2(0f, 0f));

        // First call from NMouseModeMapDrawingInput pulls the rope taut.
        var cursor = new Vec2(45f, 0f);
        LazyBrushStep first = engine.UpdateCursor(cursor);
        Assert(first.ShouldEmit, "First taut movement must emit.");
        AssertNear(first.EmittedPoint.X, 25f, 1e-3f, "First emitted X mismatch.");
        AssertNear(first.EmittedPoint.Y, 0f, 1e-3f, "First emitted Y mismatch.");

        // Second call in the same frame from NMapScreen.ProcessMouseEvent with identical coordinate.
        LazyBrushStep duplicate = engine.UpdateCursor(cursor);
        Assert(!duplicate.ShouldEmit, "Duplicate same-frame input must not emit again.");
        Assert(duplicate.PenPosition == first.PenPosition, "PenPosition must not advance on duplicate input.");
    }

    private static void LazyBrush_TautPullMaintainsExactRadius()
    {
        const float radius = 20f;
        var engine = new LazyBrushEngine(radius: radius, minEmitDistance: 1.0f);
        engine.BeginStroke(new Vec2(0f, 0f));

        // Straight horizontal pull
        for (int x = 25; x <= 200; x += 5)
        {
            var cursor = new Vec2(x, 0f);
            LazyBrushStep step = engine.UpdateCursor(cursor);
            Assert(step.IsTaut, "Pull beyond radius must be taut.");
            float dist = step.CursorPosition.DistanceTo(step.PenPosition);
            AssertNear(dist, radius, 1e-3f, $"Distance between cursor and pen must equal radius at x={x}.");
        }

        // Sharp 90-degree turn upward
        for (int y = -25; y >= -200; y -= 5)
        {
            var cursor = new Vec2(200f, y);
            LazyBrushStep step = engine.UpdateCursor(cursor);
            if (step.IsTaut)
            {
                float dist = step.CursorPosition.DistanceTo(step.PenPosition);
                AssertNear(dist, radius, 1e-3f, $"Distance after turn must equal radius at y={y}.");
            }
        }
    }

    private static void LazyBrush_JitteredArcIsSignificantlySmootherAndLighter()
    {
        var engine = new LazyBrushEngine(radius: 20f, minEmitDistance: 3.5f);
        const float arcRadius = 150f;
        const int sampleCount = 240;

        var rawPoints = new List<Vec2>(sampleCount);
        var emittedPoints = new List<Vec2>();
        var rng = new Random(1337);

        for (int i = 0; i < sampleCount; i++)
        {
            float t = (float)i / (sampleCount - 1);
            float theta = t * MathF.PI;
            float jitterR = (float)(rng.NextDouble() * 14.0 - 7.0);
            float jitterT = (float)(rng.NextDouble() * 8.0 - 4.0);
            var basePt = new Vec2(MathF.Cos(theta) * (arcRadius + jitterR), MathF.Sin(theta) * (arcRadius + jitterR));
            var pt = basePt + new Vec2(-MathF.Sin(theta) * jitterT, MathF.Cos(theta) * jitterT);
            rawPoints.Add(pt);

            if (i == 0)
            {
                engine.BeginStroke(pt);
                emittedPoints.Add(pt);
            }
            else
            {
                LazyBrushStep step = engine.UpdateCursor(pt);
                if (step.ShouldEmit)
                {
                    emittedPoints.Add(step.EmittedPoint);
                }
            }
        }

        static float ComputePolylineLength(IReadOnlyList<Vec2> pts)
        {
            float sum = 0f;
            for (int i = 1; i < pts.Count; i++)
            {
                sum += pts[i].DistanceTo(pts[i - 1]);
            }

            return sum;
        }

        static float ComputeMeanTurningAngle(IReadOnlyList<Vec2> pts)
        {
            if (pts.Count < 3)
            {
                return 0f;
            }

            float sum = 0f;
            int count = 0;
            for (int i = 2; i < pts.Count; i++)
            {
                Vec2 a = pts[i - 1] - pts[i - 2];
                Vec2 b = pts[i] - pts[i - 1];
                float la = a.Length();
                float lb = b.Length();
                if (la < 1e-4f || lb < 1e-4f)
                {
                    continue;
                }

                float cos = Math.Clamp((a.X * b.X + a.Y * b.Y) / (la * lb), -1f, 1f);
                sum += MathF.Acos(cos);
                count++;
            }

            return count == 0 ? 0f : sum / count;
        }

        float rawLen = ComputePolylineLength(rawPoints);
        float smoothLen = ComputePolylineLength(emittedPoints);
        float rawTurn = ComputeMeanTurningAngle(rawPoints);
        float smoothTurn = ComputeMeanTurningAngle(emittedPoints);

        Assert(emittedPoints.Count < rawPoints.Count * 0.65f,
            $"Expected significantly fewer emitted points (raw={rawPoints.Count}, emitted={emittedPoints.Count}).");
        Assert(smoothLen < rawLen * 0.65f,
            $"Expected much shorter stabilized polyline length (raw={rawLen:F1}, smooth={smoothLen:F1}).");
        Assert(smoothTurn < rawTurn * 0.5f,
            $"Expected much smaller mean turning angle jitter (raw={rawTurn:F3}, smooth={smoothTurn:F3}).");
    }

    private static void LazyBrush_MinEmitDistanceThrottlingAndEndStrokeNoTail()
    {
        var engine = new LazyBrushEngine(radius: 10f, minEmitDistance: 5f);
        engine.BeginStroke(new Vec2(0f, 0f));

        // Pull taut by just 2px beyond radius -> taut but below MinEmitDistance (5f)
        LazyBrushStep smallPull = engine.UpdateCursor(new Vec2(12f, 0f));
        Assert(smallPull.IsTaut, "Expected taut step.");
        Assert(!smallPull.ShouldEmit, "Small pull < MinEmitDistance must be throttled.");
        AssertNear(engine.PenPosition.X, 2f, 1e-3f, "PenPosition should still follow internally.");

        // Pull another 4px -> total 6px >= 5px, should emit
        LazyBrushStep biggerPull = engine.UpdateCursor(new Vec2(16f, 0f));
        Assert(biggerPull.ShouldEmit, "Pull >= MinEmitDistance must emit.");
        AssertNear(biggerPull.EmittedPoint.X, 6f, 1e-3f, "Emitted X mismatch.");

        Vec2 penBeforeEnd = engine.PenPosition;
        engine.EndStroke();
        Assert(!engine.IsActive, "Engine must be inactive after EndStroke.");
        Assert(engine.PenPosition == penBeforeEnd, "EndStroke must not snap pen toward cursor.");

        LazyBrushStep afterEnd = engine.UpdateCursor(new Vec2(500f, 500f));
        Assert(!afterEnd.ShouldEmit, "Inactive engine must ignore UpdateCursor.");
        Assert(engine.PenPosition == penBeforeEnd, "PenPosition must stay unchanged after EndStroke.");
    }

    private static void LazyBrush_NonFiniteInputSafelyIgnored()
    {
        var engine = new LazyBrushEngine(radius: 20f, minEmitDistance: 3.5f);
        engine.BeginStroke(new Vec2(float.NaN, 10f));
        Assert(!engine.IsActive, "Non-finite BeginStroke must safely remain inactive.");

        var start = new Vec2(50f, 50f);
        engine.BeginStroke(start);
        Assert(engine.IsActive, "Finite BeginStroke must activate engine.");

        LazyBrushStep s1 = engine.UpdateCursor(new Vec2(float.PositiveInfinity, 50f));
        Assert(!s1.ShouldEmit, "PositiveInfinity cursor must be ignored.");
        Assert(engine.PenPosition == start, "PenPosition must not become non-finite.");

        LazyBrushStep s2 = engine.UpdateCursor(new Vec2(50f, float.NaN));
        Assert(!s2.ShouldEmit, "NaN cursor must be ignored.");
        Assert(engine.PenPosition == start, "PenPosition must remain valid after NaN input.");
    }

    private static void Presets_RadiusAndCyclingOrder()
    {
        AssertNear(StabilizerPreset.Off.GetRadius(), 0f, 1e-5f, "Off radius");
        AssertNear(StabilizerPreset.Light.GetRadius(), 10f, 1e-5f, "Light radius");
        AssertNear(StabilizerPreset.Medium.GetRadius(), 20f, 1e-5f, "Medium radius");
        AssertNear(StabilizerPreset.Strong.GetRadius(), 34f, 1e-5f, "Strong radius");

        Assert(StabilizerPreset.Off.StepDown() == StabilizerPreset.Off, "Off StepDown must clamp at Off.");
        Assert(StabilizerPreset.Off.StepUp() == StabilizerPreset.Light, "Off StepUp -> Light.");
        Assert(StabilizerPreset.Light.StepUp() == StabilizerPreset.Medium, "Light StepUp -> Medium.");
        Assert(StabilizerPreset.Medium.StepUp() == StabilizerPreset.Strong, "Medium StepUp -> Strong.");
        Assert(StabilizerPreset.Strong.StepUp() == StabilizerPreset.Strong, "Strong StepUp must clamp at Strong.");
        Assert(StabilizerPreset.Strong.StepDown() == StabilizerPreset.Medium, "Strong StepDown -> Medium.");
        Assert(StabilizerPreset.Medium.StepDown() == StabilizerPreset.Light, "Medium StepDown -> Light.");
        Assert(StabilizerPreset.Light.StepDown() == StabilizerPreset.Off, "Light StepDown -> Off.");

        Assert(StabilizerPreset.Medium.GetLabel(true) == "中", "ZH label mismatch");
        Assert(StabilizerPreset.Medium.GetLabel(false) == "Mid", "EN label mismatch");
    }

    private static void Settings_SaveLoadRoundtripAndCorruptJsonFallback()
    {
        string tempDir = Path.Combine(Path.GetTempPath(), "MapDrawHelper_Tests_" + Guid.NewGuid().ToString("N"));
        string settingsPath = Path.Combine(tempDir, "nested", "settings.json");

        try
        {
            HelperSettings missing = HelperSettings.Load(settingsPath);
            Assert(missing.Preset == StabilizerPreset.Medium, "Missing file should default to Medium.");
            Assert(missing.ShowGuide, "Missing file should default ShowGuide to true.");

            var saved = new HelperSettings
            {
                Preset = StabilizerPreset.Strong,
                ShowGuide = false
            };
            saved.Save(settingsPath);
            Assert(File.Exists(settingsPath), "Settings file should be created.");

            HelperSettings loaded = HelperSettings.Load(settingsPath);
            Assert(loaded.Preset == StabilizerPreset.Strong, "Loaded Preset mismatch.");
            Assert(!loaded.ShowGuide, "Loaded ShowGuide mismatch.");

            File.WriteAllText(settingsPath, "{ invalid json ::: !!!");
            HelperSettings corrupt = HelperSettings.Load(settingsPath);
            Assert(corrupt.Preset == StabilizerPreset.Medium, "Corrupt JSON should fallback to Medium.");
            Assert(corrupt.ShowGuide, "Corrupt JSON should fallback ShowGuide to true.");

            File.WriteAllText(settingsPath, """{"Preset": 999, "ShowGuide": false}""");
            HelperSettings invalidEnum = HelperSettings.Load(settingsPath);
            Assert(invalidEnum.Preset == StabilizerPreset.Medium, "Invalid enum value should fallback to Medium.");
        }
        finally
        {
            if (Directory.Exists(tempDir))
            {
                Directory.Delete(tempDir, recursive: true);
            }
        }
    }

    private static void Harmony_AllPatchTargetsResolveInSts2Dll()
    {
        Assembly modAsm = typeof(Plugin).Assembly;
        var patchTypes = modAsm.GetTypes()
            .Where(t => t.GetCustomAttributes<HarmonyPatch>(inherit: false).Any())
            .ToList();

        Assert(patchTypes.Count >= 10, $"Expected at least 10 patch classes, found {patchTypes.Count}.");

        var harmony = new Harmony("com.cicsilver.mapdrawhelper.test.verify");
        foreach (Type patchType in patchTypes)
        {
            var classAttr = patchType.GetCustomAttribute<HarmonyPatch>(inherit: false);
            Assert(classAttr is not null, $"Missing HarmonyPatch on {patchType.FullName}");

            Type? targetType = classAttr!.info.declaringType;
            string? methodName = classAttr.info.methodName;
            Assert(targetType is not null && !string.IsNullOrWhiteSpace(methodName),
                $"Patch {patchType.FullName} does not declare valid target type/method.");

            MethodInfo? targetMethod = targetType!.GetMethod(
                methodName!,
                BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static | BindingFlags.DeclaredOnly);

            Assert(targetMethod is not null,
                $"Target method {targetType.FullName}.{methodName} not found in sts2.dll.");

            // Validate Harmony processor preparation without error
            PatchClassProcessor processor = harmony.CreateClassProcessor(patchType);
            Assert(processor is not null, $"Failed to create Harmony PatchClassProcessor for {patchType.FullName}.");

            // Validate Prefix/Postfix parameter compatibility with target method
            var targetParams = targetMethod!.GetParameters().ToDictionary(p => p.Name!, p => p.ParameterType);
            foreach (string hookName in new[] { "Prefix", "Postfix" })
            {
                MethodInfo? hook = patchType.GetMethod(hookName, BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public);
                if (hook is null)
                {
                    continue;
                }

                if (hookName == "Prefix")
                {
                    Assert(hook.ReturnType == typeof(bool) || hook.ReturnType == typeof(void),
                        $"{patchType.Name}.Prefix has unexpected return type {hook.ReturnType}.");
                }

                foreach (ParameterInfo hp in hook.GetParameters())
                {
                    string pName = hp.Name!;
                    if (pName == "__instance")
                    {
                        Assert(hp.ParameterType.IsAssignableFrom(targetType),
                            $"{patchType.Name}.{hookName} __instance type mismatch.");
                        continue;
                    }

                    if (pName.StartsWith("__", StringComparison.Ordinal))
                    {
                        continue;
                    }

                    Assert(targetParams.TryGetValue(pName, out Type? targetParamType),
                        $"{patchType.Name}.{hookName} parameter '{pName}' not found on {targetType.Name}.{methodName}.");

                    Type hookParamRaw = hp.ParameterType.IsByRef ? hp.ParameterType.GetElementType()! : hp.ParameterType;
                    Assert(hookParamRaw == targetParamType,
                        $"{patchType.Name}.{hookName} parameter '{pName}' type mismatch: {hookParamRaw} vs {targetParamType}.");
                }
            }
        }
    }

    private static void ClientOnlyContract_NoModelsNoNetMessagesNoGodotSubclasses()
    {
        Assembly modAsm = typeof(Plugin).Assembly;
        Type[] allTypes = modAsm.GetTypes();

        Type nodeType = typeof(Node);
        Type modelType = typeof(AbstractModel);
        Type netMsgType = typeof(INetMessage);

        foreach (Type t in allTypes)
        {
            Assert(!nodeType.IsAssignableFrom(t), $"Forbidden Godot.Node subclass detected: {t.FullName}");
            Assert(!modelType.IsAssignableFrom(t), $"Forbidden AbstractModel subclass detected: {t.FullName}");
            Assert(!netMsgType.IsAssignableFrom(t), $"Forbidden INetMessage implementation detected: {t.FullName}");
        }

        var initAttr = typeof(Plugin).GetCustomAttribute<ModInitializerAttribute>();
        Assert(initAttr is not null, "Plugin is missing [ModInitializer].");
        Assert(initAttr!.initializerMethod == nameof(Plugin.Initialize),
            $"ModInitializerAttribute points to '{initAttr.initializerMethod}' instead of '{nameof(Plugin.Initialize)}'.");

        MethodInfo? initMethod = typeof(Plugin).GetMethod(
            nameof(Plugin.Initialize),
            BindingFlags.Public | BindingFlags.Static);
        Assert(initMethod is not null && initMethod.GetParameters().Length == 0 && initMethod.ReturnType == typeof(void),
            "Plugin.Initialize() must be public static void Initialize().");
    }

    private static void Artifacts_ManifestAndCleanReleasePackage(bool checkDist)
    {
        string repoRoot = GetMetadata("RepoRoot", Directory.GetCurrentDirectory());
        string config = GetMetadata("BuildConfiguration", "Release");
        string modOutDir = Path.Combine(repoRoot, "src", "MapDrawHelper", "bin", config, "net9.0");

        string manifestPath = Path.Combine(modOutDir, "MapDrawHelper.json");
        string dllPath = Path.Combine(modOutDir, "MapDrawHelper.dll");
        Assert(File.Exists(dllPath), $"Built mod DLL missing: {dllPath}");
        Assert(File.Exists(manifestPath), $"Built manifest JSON missing: {manifestPath}");
        Assert(!File.Exists(Path.Combine(modOutDir, "mod_manifest.json")),
            "Output directory must not contain duplicate mod_manifest.json.");
        Assert(!File.Exists(Path.Combine(modOutDir, "sts2.dll")), "sts2.dll must not be copied.");
        Assert(!File.Exists(Path.Combine(modOutDir, "0Harmony.dll")), "0Harmony.dll must not be copied.");
        Assert(!File.Exists(Path.Combine(modOutDir, "GodotSharp.dll")), "GodotSharp.dll must not be copied.");

        ValidateManifestJson(manifestPath);

        if (checkDist)
        {
            string distModDir = Path.Combine(repoRoot, "dist", "MapDrawHelper");
            Assert(Directory.Exists(distModDir), $"Dist folder missing: {distModDir}");

            string[] files = Directory.GetFiles(distModDir)
                .Select(Path.GetFileName)
                .Where(n => n is not null)
                .Cast<string>()
                .OrderBy(n => n, StringComparer.OrdinalIgnoreCase)
                .ToArray();

            Assert(files.Length == 2
                && files[0].Equals("MapDrawHelper.dll", StringComparison.OrdinalIgnoreCase)
                && files[1].Equals("MapDrawHelper.json", StringComparison.OrdinalIgnoreCase),
                $"Dist package must contain ONLY MapDrawHelper.dll and MapDrawHelper.json. Found: [{string.Join(", ", files)}]");

            ValidateManifestJson(Path.Combine(distModDir, "MapDrawHelper.json"));
        }
    }

    private static void ValidateManifestJson(string jsonPath)
    {
        using JsonDocument doc = JsonDocument.Parse(File.ReadAllText(jsonPath));
        JsonElement root = doc.RootElement;

        Assert(root.GetProperty("id").GetString() == "MapDrawHelper", "Manifest id mismatch.");
        Assert(root.GetProperty("affects_gameplay").GetBoolean() == false, "Manifest affects_gameplay must be false.");
        Assert(root.GetProperty("has_pck").GetBoolean() == false, "Manifest has_pck must be false.");
        Assert(root.GetProperty("has_dll").GetBoolean() == true, "Manifest has_dll must be true.");
        Assert(root.GetProperty("min_game_version").GetString() == "0.111.1", "Manifest min_game_version mismatch.");
        Assert(root.GetProperty("dependencies").GetArrayLength() == 0, "Manifest dependencies must be empty.");
    }
}
