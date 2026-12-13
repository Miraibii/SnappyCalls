using System.IO.Compression;
using System.Text.Json;
using SnappyCalls;
using SnappyCalls.Core;

internal static class LimitCutTests
{
    internal static void Run(Action<string, Action> test)
    {
        test("LC: all 16 supplied DN Zenith macros match all 128 output lines exactly", () =>
        {
            using var source = JsonDocument.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Fixtures", "lc-dn-zenith-macros.json")));
            var angles = new Dictionary<string, int> { ["A"] = 0, ["2"] = 45, ["B"] = 90, ["3"] = 135, ["C"] = 180, ["4"] = 225, ["D"] = 270, ["1"] = 315 };
            var cases = source.RootElement.GetProperty("Cases").EnumerateArray().ToArray();
            Check(cases.Length == 16);
            foreach (var row in cases)
            {
                var clockwise = row.GetProperty("Direction").GetString() == "Clockwise";
                var angle = angles[row.GetProperty("FirstCloneWaymark").GetString()!];
                var expected = row.GetProperty("Lines").EnumerateArray().Select(e => e.GetString()).ToArray();
                Check(expected.Length == 8 && LimitCutObserver.Assign(angle, clockwise).Select(c => c.MacroText).SequenceEqual(expected));
            }
        });
        test("LC: screenshot NE-start clockwise example yields the exact C4 C3 B3 B2 A2 A1 D1 D4 sequence", () =>
            Check(LimitCutObserver.Assign(45, true).Select(a => a.WaymarkPair).SequenceEqual(new[] { "C4", "C3", "B3", "B2", "A2", "A1", "D1", "D4" })));
        test("LC: every cardinal/intercardinal start and either rotation assigns eight distinct DN/Zenith sectors", () =>
        {
            foreach (var clockwise in new[] { false, true })
                for (var start = 0; start < 360; start += 45)
                {
                    var calls = LimitCutObserver.Assign(start, clockwise);
                    Check(calls.Length == 8 && calls.Select(a => a.WaymarkPair).Distinct().Count() == 8);
                    Check(calls.Select(a => a.Number).SequenceEqual(Enumerable.Range(1, 8)));
                    Check(calls.All(a => a.AngleDegrees is >= 0 and < 360));
                }
            Check(LimitCutObserver.Assign(double.NaN, false).Length == 0);
            Check(LimitCutObserver.Assign(20, false).Length == 0);
        });
        test("LC: all sixteen observed clone sequences work across the north-angle wrap", () =>
        {
            uint[] ids = [0x150, 0x151, 0x152, 0x153, 0x1B5, 0x1B6, 0x1B7, 0x1B8];
            foreach (var clockwise in new[] { false, true })
                for (var start = 0; start < 360; start += 45)
                {
                    var solver = new LimitCutObserver(); var result = new List<LimitCutAssignment>();
                    for (var tick = 0; tick <= 240; tick++)
                    {
                        var clones = Enumerable.Range(0, 8).Select(i =>
                        {
                            var radians = (start + i * (clockwise ? 45 : -45)) * Math.PI / 180;
                            return tick >= 18 + i * 40 ? new LimitCutClone((uint)(201 + i), UmadLimitCutIds.Clone,
                                (float)(100 + 20 * Math.Sin(radians)), (float)(100 - 20 * Math.Cos(radians)))
                                : new LimitCutClone((uint)(201 + i), UmadLimitCutIds.Clone, 100, 100);
                        }).ToArray();
                        var markers = tick == 220 ? ids.Select((id, i) => new LockonObservation(11, (uint)(101 + i), id)).ToArray() : [];
                        result.AddRange(solver.Observe(new(tick / 20.0, true, 101, clones, markers)));
                    }
                    Check(solver.Fault == null && result.Count == 8 && solver.BossClockwise == clockwise);
                    Check(result.Select(r => r.WaymarkPair).SequenceEqual(LimitCutObserver.Assign(start, clockwise).Select(r => r.WaymarkPair)));
                }
        });
        test("LC: three reconstructed real-position captures reproduce all eight targets without repeated calls", () =>
        {
            for (var run = 1; run <= 3; run++)
            {
                var capture = Load(run); capture.Validate(); var solver = new LimitCutObserver();
                var calls = capture.Frames.SelectMany(f => new[] { f, f }).SelectMany(solver.Observe).ToArray();
                using var evidence = Evidence(run);
                Check(solver.Fault == null && calls.Length == 8 && solver.NumberCount == 8 && solver.LocalNumber == 1);
                Check(calls.Select(c => $"{c.Number} -> {c.WaymarkPair}").SequenceEqual(evidence.RootElement.GetProperty("Expected").EnumerateArray().Select(e => e.GetString())));
                Check(capture.Source.StartsWith("Imported BossMod"));
                Check(evidence.RootElement.GetProperty("ObservedPlayersAtFirstFinal").EnumerateArray().All(p => p.GetProperty("ErrorDegrees").GetDouble() < 8));
            }
        });
        test("LC: complete-number position recognition retains more than twelve seconds before recorded final effects", () =>
        {
            for (var run = 1; run <= 3; run++)
            {
                var solver = new LimitCutObserver(); double? emitted = null;
                foreach (var frame in Load(run).Frames)
                    if (solver.Observe(frame).Length > 0) emitted = frame.TimeSeconds;
                using var evidence = Evidence(run);
                Check(emitted.HasValue && evidence.RootElement.GetProperty("FirstFinalAtSeconds").GetDouble() - emitted.Value > 12);
            }
        });
        test("LC: missing one number never invents or emits partial assignments", () =>
        {
            var solver = new LimitCutObserver();
            var calls = Load(1).Frames.Select(f => f with { Markers = f.Markers.Where(m => m.MarkerId != 0x1B8).ToArray() }).SelectMany(solver.Observe).ToArray();
            Check(calls.Length == 0 && solver.NumberCount == 7 && !solver.Issued);
        });
        test("LC: wrong boss context and unknown clone IDs cannot trigger", () =>
        {
            foreach (var wrongContext in new[] { true, false })
            {
                var solver = new LimitCutObserver();
                var calls = Load(1).Frames.Select(f => wrongContext ? f with { ContextConfirmed = false }
                    : f with { Clones = f.Clones.Select(c => c with { BaseId = 999 }).ToArray() }).SelectMany(solver.Observe).ToArray();
                Check(calls.Length == 0);
            }
        });
        test("LC: capture started after several placements fails closed", () =>
        {
            var frames = Load(1).Frames; var index = Array.FindIndex(frames, f => f.Clones.Length >= 3);
            var solver = new LimitCutObserver();
            var calls = frames.Skip(index).SelectMany(solver.Observe).ToArray();
            Check(calls.Length == 0 && solver.Fault != null);
        });
        test("LC: a lost marker stream or an observation gap stops assignments", () =>
        {
            var frames = Load(1).Frames;
            foreach (var unreliable in new[] { true, false })
            {
                var solver = new LimitCutObserver();
                var changed = frames.Select(f => unreliable && f.TimeSeconds > 3 ? f with { StreamReliable = false } : f)
                    .Where(f => unreliable || f.TimeSeconds < 3 || f.TimeSeconds > 4).ToArray();
                Check(changed.SelectMany(solver.Observe).Count() == 0 && solver.Fault != null);
            }
        });
        test("LC: conflicting number ownership or a late marker cannot trigger", () =>
        {
            foreach (var late in new[] { true, false })
            {
                var solver = new LimitCutObserver();
                var frames = Load(1).Frames.Select(f => f with
                {
                    Markers = f.Markers.Select(m => late
                    ? m with { TimeSeconds = m.TimeSeconds - 2 } : m with { EntityId = 101 }).ToArray()
                });
                Check(frames.SelectMany(solver.Observe).Count() == 0 && solver.Fault != null);
            }
        });
        test("LC: malformed coordinates, clock values and capture bounds are rejected", () =>
        {
            var solver = new LimitCutObserver();
            Check(solver.Observe(new(double.NaN, true, 1, [], [])).Length == 0 && solver.Fault != null);
            solver = new();
            Check(solver.Observe(new(0, true, 1, [new(1, UmadLimitCutIds.Clone, float.NaN, 100)], [])).Length == 0 && solver.Fault != null);
            var capture = Load(1); capture.Frames = new LimitCutFrame[2401];
            try { capture.Validate(); throw new Exception("Expected oversized capture rejection"); } catch (InvalidDataException) { }
        });
        test("LC: JSON roundtrip remains value-only and a fresh observer permits a new exercise", () =>
        {
            var data = JsonSerializer.Deserialize<LimitCutRecording>(JsonSerializer.Serialize(Load(3)))!; data.Validate();
            foreach (var solver in new[] { new LimitCutObserver(), new LimitCutObserver() })
                Check(data.Frames.SelectMany(solver.Observe).Count() == 8);
        });
    }

    private static LimitCutRecording Load(int run)
    {
        using var stream = new GZipStream(File.OpenRead(Path.Combine(AppContext.BaseDirectory, "Fixtures", $"lc-real-position-{run}.json.gz")), CompressionMode.Decompress);
        return JsonSerializer.Deserialize<LimitCutRecording>(stream)!;
    }
    private static JsonDocument Evidence(int run) => JsonDocument.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Fixtures", $"lc-real-position-{run}-evidence.json")));
    private static void Check(bool value) { if (!value) throw new Exception("LC assertion failed"); }
}
