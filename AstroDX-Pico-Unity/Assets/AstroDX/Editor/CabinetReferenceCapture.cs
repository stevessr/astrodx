using System;
using System.IO;
using AstroDX.Runtime;
using AstroDX.Runtime.Presentation;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.UI;

namespace AstroDX.Editor
{
    // Renders the actual menu code in a clean scene, without the headset's lens projection.
    public static class CabinetReferenceCapture
    {
        const int Size = 900;

        static void ExportAudio(string output)
        {
            string directory = Path.Combine(output, "audio");
            Directory.CreateDirectory(directory);
            using var player = new HitSoundPlayer(null);
            foreach (CabinetCue cue in Enum.GetValues(typeof(CabinetCue)))
                WriteWave(directory, player.CabinetCueClip(cue), "Cabinet_" + cue);
            foreach (var clip in new[] { player.ButtonTickClip, player.CoinClip, player.TapClip,
                player.ExClip, player.BreakClip, player.BreakGreatClip, player.TouchClip,
                player.SlideClip, player.SlideTickClip, player.TouchFireworksClip })
                WriteWave(directory, player.ResolveClip(clip, true), clip.name);
        }

        static void WriteWave(string directory, AudioClip clip, string cueName)
        {
            var pcm = new float[clip.samples * clip.channels];
            if (!clip.GetData(pcm, 0))
                throw new InvalidOperationException("Could not read " + clip.name);
            using var stream = File.Create(Path.Combine(directory, cueName + ".wav"));
            using var writer = new BinaryWriter(stream);
            int bytes = pcm.Length * 2;
            writer.Write(new byte[] { 82, 73, 70, 70 }); // RIFF
            writer.Write(36 + bytes);
            writer.Write(new byte[] { 87, 65, 86, 69, 102, 109, 116, 32 }); // WAVEfmt
            writer.Write(16);
            writer.Write((short)1); // PCM
            writer.Write((short)clip.channels);
            writer.Write(clip.frequency);
            writer.Write(clip.frequency * clip.channels * 2);
            writer.Write((short)(clip.channels * 2));
            writer.Write((short)16);
            writer.Write(new byte[] { 100, 97, 116, 97 }); // data
            writer.Write(bytes);
            foreach (float sample in pcm)
                writer.Write((short)Mathf.RoundToInt(Mathf.Clamp(sample, -1f, 1f) * 32767f));
        }

        public static void Run()
        {
            if (!Application.isBatchMode || SystemInfo.graphicsDeviceType == UnityEngine.Rendering.GraphicsDeviceType.Null)
                throw new InvalidOperationException("Run in batch mode with a graphics device (omit -nographics).");
            string output = Environment.GetEnvironmentVariable("ASTRODX_CAPTURE_DIR");
            if (string.IsNullOrWhiteSpace(output))
                throw new InvalidOperationException("Set ASTRODX_CAPTURE_DIR to a local output directory.");
            string fpsOverride = Environment.GetEnvironmentVariable("ASTRODX_CAPTURE_FINISH_FPS");
            int finishFps = 0;
            if (!string.IsNullOrEmpty(fpsOverride) &&
                (!int.TryParse(fpsOverride, out finishFps) || finishFps < 1 || finishFps > 120))
                throw new InvalidOperationException("ASTRODX_CAPTURE_FINISH_FPS must be an integer from 1 to 120.");
            Directory.CreateDirectory(output);
            ExportAudio(output);
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            var root = new GameObject("Cabinet reference fixture");
            var camera = new GameObject("Orthographic capture").AddComponent<Camera>();
            camera.transform.SetParent(root.transform);
            camera.transform.position = new Vector3(0f, 0f, -2f);
            camera.orthographic = true;
            camera.orthographicSize = 0.45f;
            camera.clearFlags = CameraClearFlags.SolidColor;
            camera.backgroundColor = Color.black;
            camera.allowHDR = false;
            camera.allowMSAA = false;
            camera.stereoTargetEye = StereoTargetEyeMask.None;
            camera.enabled = false;
            var board = new GameObject("Board").transform;
            board.SetParent(root.transform);
            var menu = new MenuUi(root.transform, camera);
            menu.SetLanguage(1);
            menu.SetLibrary(new ContentIndex { Songs = new[] {
                new SongRecord { Id = "fixture", Title = "REFERENCE TRACK", Artist = "AstroDX", Difficulties = new[] {
                    new DifficultyRecord { Index = 2, Name = "Basic", Level = "5" },
                    new DifficultyRecord { Index = 3, Name = "Advanced", Level = "8" },
                    new DifficultyRecord { Index = 4, Name = "Expert", Level = "11" }
                } }
            } }, null, "");
            menu.SetSpatialMenu(false);
            menu.SetCabinetMenuMode(true);
            menu.PlaceCabinetMenu(board, 0.45f, null);

            var target = new RenderTexture(Size, Size, 24, RenderTextureFormat.ARGB32);
            var png = new Texture2D(Size, Size, TextureFormat.RGB24, false);
            var upper = (RectTransform)menu.ArcadeUpperCanvas.transform;
            var upperSize = Vector2Int.RoundToInt(upper.rect.size);
            var upperTarget = new RenderTexture(upperSize.x, upperSize.y, 24, RenderTextureFormat.ARGB32);
            var upperPng = new Texture2D(upperSize.x, upperSize.y, TextureFormat.RGB24, false);
            var previous = RenderTexture.active;
            camera.targetTexture = target;

            void Snap(string name, bool upperOnly = false, bool settleMenu = true)
            {
                if (settleMenu)
                    for (int frame = 0; frame < 180; frame++)
                        menu.TickMenuAnimations(1f / 60f);
                Canvas.ForceUpdateCanvases();

                var position = camera.transform.position;
                var ortho = camera.orthographicSize;
                var buffer = upperOnly ? upperTarget : target;
                var texture = upperOnly ? upperPng : png;
                try
                {
                    camera.targetTexture = buffer;
                    if (upperOnly)
                    {
                        var center = upper.TransformPoint(upper.rect.center);
                        camera.transform.position = new Vector3(center.x, center.y, position.z);
                        camera.orthographicSize = upper.rect.height * Mathf.Abs(upper.lossyScale.y) * 0.5f;
                    }
                    camera.Render();
                    RenderTexture.active = buffer;
                    texture.ReadPixels(new Rect(0, 0, texture.width, texture.height), 0, 0);
                    texture.Apply();
                    File.WriteAllBytes(Path.Combine(output, name + ".png"), texture.EncodeToPNG());
                }
                finally
                {
                    camera.targetTexture = target;
                    camera.transform.position = position;
                    camera.orthographicSize = ortho;
                }
            }

            try
            {
                menu.ShowPanel(UiPanel.Library);
                Snap("01-category");
                menu.ArcadeDiscCanvas.transform.Find("Categories/Folder0").GetComponent<Button>().onClick.Invoke();
                Snap("02-song");
                Snap("02b-song-upper", upperOnly: true);
                menu.NavigateCabinetDisc(1UL << 3);
                Snap("03-difficulty");
                menu.NavigateCabinetDisc(1UL << 3);
                Snap("04-options");
                menu.ShowPanel(UiPanel.Settings);
                Snap("05-settings");
                var score = new ScoreSnapshot { Achievement = 100.75, CriticalPerfect = 99, Perfect = 1,
                    TotalNotes = 100, JudgedNotes = 100, Combo = 100, MaxCombo = 100,
                    DxScore = 299, MaxDxScore = 300, ClearStatus = ClearStatus.AllPerfect };
                menu.SetResults("REFERENCE TRACK  [Expert 11+]", in score, score.Achievement,
                    false, false, 0, "REFERENCE TRACK", "Expert", "11+");
                var resultCells = new int[25];
                resultCells[0] = 64;
                resultCells[5] = 12;
                resultCells[10] = 11;
                resultCells[15] = 11;
                resultCells[20] = 1;
                resultCells[21] = 1;
                menu.SetCabinetResultJudgements(resultCells);
                menu.ShowPanel(UiPanel.Results);
                Snap("06-result");
                Snap("06b-result-upper", upperOnly: true);
                menu.SetLoading(UiLocalization.Get(1, UiText.LoadingChart), cabinetTransition: true);
                menu.ShowPanel(UiPanel.Loading);
                Snap("06c-loading");
                Snap("06d-loading-upper", upperOnly: true);

                menu.ShowPanel(UiPanel.None);
                board.localScale = Vector3.one * 0.42f;
                var materials = new VisualMaterialCache();
                var visual = new BoardVisual(board, materials);
                visual.SetCabinetPlayfield(true);
                using var skin = new SkinService();
                var field = new NoteFieldRenderer(board, skin, UiTheme.GetFont(1), materials) { UseCabinetNoteArt = true };
                var chart = new RhythmChart
                {
                    Title = "REFERENCE TRACK", Difficulty = "Expert", Level = "11", EndTime = 3,
                    Notes = new[]
                    {
                        new NoteDefinition { Id = 0, Kind = NoteKind.Tap, Time = 1,
                            Location = new BoardLocation(SensorGroup.Tap, 0) },
                        new NoteDefinition { Id = 1, Kind = NoteKind.Tap, Time = 2, Flags = NoteFlags.Each,
                            Location = new BoardLocation(SensorGroup.Tap, 1) },
                        new NoteDefinition { Id = 2, Kind = NoteKind.Tap, Time = 2, Flags = NoteFlags.Each,
                            Location = new BoardLocation(SensorGroup.Tap, 6) },
                        new NoteDefinition { Id = 3, Kind = NoteKind.Hold, Time = 2.4, Duration = 0.6,
                            Location = new BoardLocation(SensorGroup.Tap, 4) },
                        new NoteDefinition { Id = 4, Kind = NoteKind.Touch, Time = 2.6,
                            Location = new BoardLocation(SensorGroup.C, 0) }
                    }
                };
                var engine = new GameplayEngine(chart);
                field.Prepare(chart);
                for (int tick = 0; tick <= 57; tick++)
                    field.Tick(tick / 60.0, engine.States, 1f / 60f);
                visual.UpdateCenterDisplay(engine.Score, true, true);
                Snap("07-play-approach");
                var tap = new SensorFrame(1, 1, 0);
                engine.Judged += judgement => field.HandleJudgement(in judgement);
                engine.Tick(1, tap);
                field.Tick(1, engine.States, 1f / 60f);
                visual.UpdateCenterDisplay(engine.Score, true, true);
                Snap("08-play-hit");
                visual.SetCabinetPlayfield(true, sensorGuide: true);
                Snap("08e-play-touch-guide");
                visual.SetCabinetPlayfield(true);
                menu.ShowCabinetLiveScore(chart.Title, chart.Difficulty, chart.Level, engine.Score);
                Snap("08b-play-upper", upperOnly: true);
                var holdChart = new RhythmChart
                {
                    Notes = new[] { new NoteDefinition { Id = 0, Kind = NoteKind.Hold, Time = 1.5,
                        Duration = 0.45, Location = new BoardLocation(SensorGroup.Tap, 1) } },
                    EndTime = 2.5
                };
                var holdEngine = new GameplayEngine(holdChart);
                field.Prepare(holdChart);
                for (int tick = 0; tick <= 85; tick++)
                    field.Tick(tick / 60.0, holdEngine.States, 1f / 60f);
                Snap("08c-play-hold");
                var fireworkChart = new RhythmChart
                {
                    Notes = new[] { new NoteDefinition { Id = 0, Kind = NoteKind.Touch, Time = 1,
                        Flags = NoteFlags.Fireworks, Location = new BoardLocation(SensorGroup.C, 0) } },
                    EndTime = 2
                };
                var fireworksEngine = new GameplayEngine(fireworkChart);
                field.Prepare(fireworkChart);
                var fireworkHit = new Judgement(0, NoteKind.Touch, NoteFlags.Fireworks, JudgeGrade.CriticalPerfect, 0);
                field.HandleJudgement(in fireworkHit);
                field.Tick(1.14, fireworksEngine.States, 0.14f);
                Snap("08d-play-touch-firework");
                var slideChart = new RhythmChart
                {
                    Notes = new[] { new NoteDefinition { Id = 0, Kind = NoteKind.Slide, Time = 1,
                        SlideDelay = 0.5, Duration = 1, Location = new BoardLocation(SensorGroup.Tap, 0),
                        Segments = new[] { new SlideSegmentDefinition { Shape = SlideShape.StraightLine,
                            Vertices = new[] { new BoardLocation(SensorGroup.Tap, 4) } } } } },
                    EndTime = 2.5
                };
                var slideEngine = new GameplayEngine(slideChart);
                field.Prepare(slideChart);
                for (int tick = 0; tick <= 94; tick++)
                    field.Tick(tick / 60.0, slideEngine.States, 1f / 60f);
                Snap("09-play-slide");
                field.Clear();
                visual.ShowCabinetFinishBanner(ClearStatus.FullCombo);
                visual.AnimateCabinetFinishBanner(0.95f);
                Snap("10-play-full-combo");
                visual.AnimateCabinetFinishBanner(2.2f);
                Snap("10b-play-full-combo-settled");
                visual.ShowCabinetFinishBanner(ClearStatus.AllPerfect);
                visual.AnimateCabinetFinishBanner(0.95f);
                Snap("10c-play-all-perfect");

                if (finishFps > 0)
                {
                    foreach (var status in new[] { ClearStatus.FullCombo, ClearStatus.AllPerfect })
                    {
                        string relative = Path.Combine("finish", status.ToString());
                        string sequence = Path.Combine(output, relative);
                        Directory.CreateDirectory(sequence);
                        if (Directory.GetFiles(sequence, "frame-*.png").Length != 0)
                            throw new InvalidOperationException("Choose a clean output directory for finish sequences: " + sequence);
                        visual.ShowCabinetFinishBanner(status);
                        int endFrame = Mathf.CeilToInt(BoardVisual.CabinetFinishSeconds * finishFps);
                        using var timestamps = new StreamWriter(Path.Combine(sequence, "frames.csv"));
                        timestamps.WriteLine("file,elapsed_seconds,phase");
                        for (int frame = 0; frame <= endFrame; frame++)
                        {
                            double elapsed = frame / (double)finishFps;
                            if (frame < endFrame)
                                visual.AnimateCabinetFinishBanner((float)elapsed);
                            else
                                visual.HideCabinetFinishBanner();
                            string name = $"frame-{frame:D4}";
                            Snap(Path.Combine(relative, name), settleMenu: false);
                            timestamps.WriteLine(FormattableString.Invariant(
                                $"{name}.png,{elapsed:F9},{(frame < endFrame ? "celebration" : "banner-hidden")}"));
                        }
                    }
                }
            }
            finally
            {
                RenderTexture.active = previous;
                camera.targetTexture = null;
                UnityEngine.Object.DestroyImmediate(target);
                UnityEngine.Object.DestroyImmediate(png);
                UnityEngine.Object.DestroyImmediate(upperTarget);
                UnityEngine.Object.DestroyImmediate(upperPng);
                UnityEngine.Object.DestroyImmediate(root);
            }
        }
    }
}
