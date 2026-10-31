using System;
using System.Linq;
using MCPForUnity.Editor.Helpers;
using MCPForUnity.Editor.Tools;
using Newtonsoft.Json.Linq;
using RootView.Bridge;
using RootView.EditorTools;
using RootView.Physics;
using RootView.Rendering;
using PhysicsEvent = RootView.Physics.Event;

namespace MCPCustomTools
{
    /// <summary>
    /// RootView's state as the editor holds it, for checking over MCP instead of by eye.
    /// Named detector_inspect because the ROOT MCP server already owns root_inspect.
    ///
    /// Anything that needs ROOT (open, compare, geometry) runs as a polled job: the bridge works on
    /// another thread while this tool answers "pending", and the server asks again with
    /// action=status. ROOT takes tens of seconds on a full detector, and an editor whose main
    /// thread sits waiting for it drops its MCP session.
    /// </summary>
    [McpForUnityTool(
        name: "detector_inspect",
        RequiresPolling = true, PollAction = "status", MaxPollSeconds = 900,
        Description = "Reports RootView state in the ROOT project: discovered toolchain (ROOT, Geant4, cmake...), the bridge and its capabilities, and the event queue (current event, clock, sinks). section = all | toolchain | bridge | queue | renderers. Pass open=<path> to convert a GDML or ROOT geometry file and show it in the scene (with vis_level, default 3). Pass refresh=true to rediscover tools. Pass geometry=<path> to run the bridge's inspect on a GDML or ROOT geometry file.")]
    public static class DetectorInspect
    {
        public class Parameters
        {
            [ToolParameter("Leave empty. The server sets this to 'status' when polling a job that is still running.", Required = false)]
            public string action { get; set; }

            [ToolParameter("Which part to report: all, toolchain, bridge, queue, renderers, none", Required = false, DefaultValue = "all")]
            public string section { get; set; }

            [ToolParameter("Rediscover the toolchain first", Required = false, DefaultValue = "false")]
            public bool refresh { get; set; }

            [ToolParameter("Path of a geometry file to run the bridge's inspect on", Required = false)]
            public string geometry { get; set; }

            [ToolParameter("Path of a geometry file to convert and show in the open scene", Required = false)]
            public string open { get; set; }

            [ToolParameter("Compare what is drawn with ROOT's own ray cast from a direction: front, side, top or iso. Optionally limit to a box with region=xmin,ymin,zmin,xmax,ymax,zmax (cm, detector frame); diff=<png path> writes the pictures.", Required = false)]
            public string compare { get; set; }

            [ToolParameter("Box for 'compare', cm in the detector frame: xmin,ymin,zmin,xmax,ymax,zmax", Required = false)]
            public string region { get; set; }

            [ToolParameter("PNG path for the comparison pictures", Required = false)]
            public string diff { get; set; }

            [ToolParameter("Pixels along the longer side of the comparison image", Required = false, DefaultValue = "512")]
            public int pixels { get; set; }

            [ToolParameter("Segments per full circle for 'open' (0 = the bridge's default)", Required = false, DefaultValue = "0")]
            public int segments { get; set; }

            [ToolParameter("Sectional view on or off: a wedge removed about the axis, facing the camera", Required = false)]
            public string sectional { get; set; }

            [ToolParameter("Opening angle of the sectional view, degrees, 0 to 360", Required = false)]
            public string opening { get; set; }

            [ToolParameter("Rotation of the sectional view's wedge about the axis, degrees", Required = false)]
            public string rotation { get; set; }

            [ToolParameter("Whether the wedge follows the camera: on or off", Required = false)]
            public string follow { get; set; }

            [ToolParameter("What the section cuts along: auto, x, y, z (a wedge about that axis) or xy, yz, zx (the plane they span)", Required = false)]
            public string cut_along { get; set; }

            [ToolParameter("Where the section's plane is along its axis, metres in the detector's frame; prefix with '-' sign as needed, append 'flip' to remove the other side", Required = false)]
            public string plane_offset { get; set; }

            [ToolParameter("The camera's cut: 'off', or its distance in front of the camera in metres", Required = false)]
            public string camera_cut { get; set; }

            [ToolParameter("For 'compare': also cut away everything nearer than a plane across the view, this many cm beyond the compared region's centre", Required = false)]
            public string cut_depth { get; set; }

            [ToolParameter("Names on the detector's parts: on or off", Required = false)]
            public string labels { get; set; }

            [ToolParameter("Exploded view on or off: subsystems moved apart along the axis", Required = false)]
            public string exploded { get; set; }

            [ToolParameter("Separation of the exploded view, 0 to 1", Required = false)]
            public string separation { get; set; }

            [ToolParameter("Axis for both views: auto, x, y or z", Required = false)]
            public string axis { get; set; }

            [ToolParameter("Zoom the Scene view about what is under a viewport point: 'x,y,factor' with x,y in 0..1 and factor below 1 zooming in. 'check' reports where the last zoom's target is on screen now.", Required = false)]
            public string zoom { get; set; }

            [ToolParameter("Colour source for what is shown: auto, file, subsystem or material", Required = false)]
            public string colours { get; set; }

            [ToolParameter("Visibility level for 'open' and for re-showing: levels below the world that are drawn", Required = false, DefaultValue = "-1")]
            public int vis_level { get; set; }
        }

        /// <summary>One request that needs ROOT, worked through in stages across polls.</summary>
        private sealed class Job
        {
            public JObject Result = new JObject();
            public string Section;
            public DateTime Started = DateTime.UtcNow;

            public string OpenFile;
            public int VisLevel, Segments;
            public System.Threading.Tasks.Task<BridgeResult> Conversion;
            public string Bundle;

            public string Compare, Region, Diff, CutDepth;
            public int Pixels;
            public ReferenceComparison.Pending Comparison;

            public string InspectFile;
            public System.Threading.Tasks.Task<BridgeResult> Inspection;
        }

        private static Job job;

        public static object HandleCommand(JObject @params)
        {
            try
            {
                if ((@params?["action"]?.ToString() ?? string.Empty).ToLowerInvariant() == "status") return Advance();

                string section = (@params?["section"]?.ToString() ?? "all").ToLowerInvariant();
                int visLevel = @params?["vis_level"]?.ToObject<int?>() ?? -1;
                string colours = @params?["colours"]?.ToString();
                string open = @params?["open"]?.ToString();
                string compare = @params?["compare"]?.ToString();
                string geometry = @params?["geometry"]?.ToString();
                bool needsRoot = !string.IsNullOrEmpty(open) || !string.IsNullOrEmpty(compare) || !string.IsNullOrEmpty(geometry);
                if (needsRoot && job != null)
                    return new ErrorResponse($"detector_inspect is still working on an earlier request (started {(DateTime.UtcNow - job.Started).TotalSeconds:F0} s ago).");

                if (!string.IsNullOrEmpty(colours))
                {
                    if (!Enum.TryParse(colours, true, out ColourSource source))
                        return new ErrorResponse("colours must be one of: auto, file, subsystem, material");
                    foreach (DetectorRenderer renderer in DetectorRenderer.All) renderer.ColourSource = source;
                    if (string.IsNullOrEmpty(open) && visLevel < 0) visLevel = DetectorRenderer.All.Count > 0 ? DetectorRenderer.All[0].VisLevel : -1;
                }
                if (@params?["refresh"]?.ToObject<bool?>() ?? false) Toolchain.Refresh();
                JToken viewChange = ApplyView(@params);
                JToken zoomed = ApplyZoom(@params?["zoom"]?.ToString());
                if (string.IsNullOrEmpty(open) && visLevel >= 0)
                {
                    foreach (DetectorRenderer renderer in DetectorRenderer.All)
                    {
                        renderer.VisLevel = visLevel;
                        renderer.Rebuild();
                    }
                    UnityEditor.SceneView.RepaintAll();
                    section = section == "all" ? "renderers" : section;
                }

                if (!needsRoot)
                {
                    var immediate = new JObject();
                    if (viewChange != null) { immediate["view"] = viewChange; section = section == "all" ? "none" : section; }
                    if (zoomed != null) { immediate["zoom"] = zoomed; section = section == "all" ? "none" : section; }
                    if (section == "view") immediate["view"] = ViewSection();
                    return new SuccessResponse("RootView state", Sections(immediate, section));
                }

                if (section == "all") section = string.IsNullOrEmpty(compare) ? "renderers" : "none";
                job = new Job
                {
                    Section = section, OpenFile = open, VisLevel = visLevel, Segments = @params?["segments"]?.ToObject<int?>() ?? 0,
                    Compare = compare?.ToLowerInvariant(), Region = @params?["region"]?.ToString(), Diff = @params?["diff"]?.ToString(), CutDepth = @params?["cut_depth"]?.ToString(),
                    Pixels = Math.Max(16, @params?["pixels"]?.ToObject<int?>() ?? 512), InspectFile = geometry,
                };
                return Advance();
            }
            catch (Exception failure)
            {
                job = null;
                return new ErrorResponse($"detector_inspect failed: {failure.Message}");
            }
        }

        private static DetectorView CurrentView()
        {
            foreach (DetectorRenderer renderer in DetectorRenderer.All)
            {
                if (renderer == null) continue;
                return DetectorImport.ViewOf(renderer);
            }
            return null;
        }

        private static bool? OnOff(string text)
        {
            if (string.IsNullOrEmpty(text)) return null;
            text = text.ToLowerInvariant();
            return text == "on" || text == "true" || text == "1" || text == "yes";
        }

        private static JToken ApplyView(JObject p)
        {
            bool? sectional = OnOff(p?["sectional"]?.ToString()), exploded = OnOff(p?["exploded"]?.ToString());
            string opening = p?["opening"]?.ToString(), separation = p?["separation"]?.ToString(), axis = p?["axis"]?.ToString();
            bool? follow = OnOff(p?["follow"]?.ToString()), labels = OnOff(p?["labels"]?.ToString());
            string rotation = p?["rotation"]?.ToString(), cameraCut = p?["camera_cut"]?.ToString();
            string cutAlong = p?["cut_along"]?.ToString(), planeOffset = p?["plane_offset"]?.ToString();
            if (labels != null) DetectorLabels.Enabled = labels.Value;
            if (sectional == null && exploded == null && follow == null && labels == null && string.IsNullOrEmpty(opening) && string.IsNullOrEmpty(separation) &&
                string.IsNullOrEmpty(axis) && string.IsNullOrEmpty(rotation) && string.IsNullOrEmpty(cameraCut) && string.IsNullOrEmpty(cutAlong) && string.IsNullOrEmpty(planeOffset))
                return null;
            DetectorView view = CurrentView();
            if (view == null) return new JObject { ["error"] = "no detector is shown" };
            var number = System.Globalization.CultureInfo.InvariantCulture;
            if (!string.IsNullOrEmpty(axis) && Enum.TryParse(axis, true, out ViewAxis chosen)) view.Axis = chosen;
            if (!string.IsNullOrEmpty(opening)) view.OpeningDegrees = float.Parse(opening, number);
            if (!string.IsNullOrEmpty(rotation)) view.RotationDegrees = float.Parse(rotation, number);
            if (follow != null) view.FollowCamera = follow.Value;
            if (!string.IsNullOrEmpty(cutAlong) && Enum.TryParse(cutAlong, true, out SectionAxes along)) view.SectionAxes = along;
            if (!string.IsNullOrEmpty(planeOffset))
            {
                bool flip = planeOffset.IndexOf("flip", StringComparison.OrdinalIgnoreCase) >= 0;
                string metresText = planeOffset.ToLowerInvariant().Replace("flip", "").Trim();
                if (metresText.Length > 0) view.PlaneOffset = float.Parse(metresText, number);
                view.PlaneFlip = flip;
            }
            if (!string.IsNullOrEmpty(cameraCut))
            {
                if (float.TryParse(cameraCut, System.Globalization.NumberStyles.Float, number, out float metres))
                {
                    view.CameraCutDistance = metres;
                    view.CameraCut = true;
                }
                else view.CameraCut = OnOff(cameraCut) == true;
            }
            if (!string.IsNullOrEmpty(separation)) view.Separation = float.Parse(separation, number);
            if (sectional != null) view.Sectional = sectional.Value;
            UnityEditor.EditorApplication.delayCall += () => DetectorImport.RememberView(view);
            if (exploded != null) view.Exploded = exploded.Value;
            UnityEditor.SceneView.RepaintAll();
            return ViewSection();
        }

        private static JToken ViewSection()
        {
            DetectorView view = CurrentView();
            if (view == null) return new JObject { ["error"] = "no detector is shown" };
            DetectorRenderer renderer = view.GetComponent<DetectorRenderer>();
            int a = view.ExplodeAxisResolved;
            double Along(Vec3 v) => a == 0 ? v.X : a == 1 ? v.Y : v.Z;

            // Where everything ended up along the axis: what the exploded view's promises are checked on.
            int moved = 0, central = 0, sideOverlaps = 0, orderBroken = 0;
            double largest = 0;
            var side = new System.Collections.Generic.List<DetectorRenderer.Subsystem>();
            var layers = new JArray();
            foreach (DetectorRenderer.Subsystem part in renderer.Subsystems)
            {
                if (part.Solids == 0) continue;
                double offset = Along(part.Offset);
                if (Math.Abs(offset) > 1e-9) moved++;
                largest = Math.Max(largest, Math.Abs(offset));
                if (Along(part.Min) < 0 && Along(part.Max) > 0) { central++; layers.Add(new JObject { ["name"] = part.Name, ["offsetCm"] = Math.Round(offset, 1) }); }
                else side.Add(part);
            }
            // Parts beside the centre: same order as assembled, and no pair overlapping that did not before.
            side.Sort((x, y) => (Along(x.Min) + Along(x.Max)).CompareTo(Along(y.Min) + Along(y.Max)));
            for (int i = 0; i + 1 < side.Count; i++)
            {
                DetectorRenderer.Subsystem lower = side[i], upper = side[i + 1];
                bool sameSide = (Along(lower.Min) + Along(lower.Max) < 0) == (Along(upper.Min) + Along(upper.Max) < 0);
                if (!sameSide) continue;
                double before = Along(upper.Min) - Along(lower.Max), after = before + Along(upper.Offset) - Along(lower.Offset);
                if (Along(lower.Offset) + Along(lower.Min) + Along(lower.Max) > Along(upper.Offset) + Along(upper.Min) + Along(upper.Max) + 1e-6) orderBroken++;
                if (before >= 0 && after < -1e-6) sideOverlaps++;
            }
            return new JObject
            {
                ["axis"] = view.Axis.ToString(), ["resolvedAxis"] = "xyz"[a].ToString(),
                ["sectional"] = view.Sectional, ["openingDegrees"] = view.OpeningDegrees,
                ["rotationDegrees"] = view.RotationDegrees, ["followCamera"] = view.FollowCamera,
                ["cutAlong"] = view.SectionAxes.ToString(), ["sectionIsPlane"] = view.SectionIsPlane, ["sectionAxis"] = "xyz"[view.SectionAxis].ToString(),
                ["planeOffsetM"] = view.PlaneOffset, ["planeFlip"] = view.PlaneFlip, ["sectionHandles"] = SectionHandles.LastDrawn,
                ["cameraCut"] = view.CameraCut, ["cameraCutDistanceM"] = view.CameraCutDistance,
                ["canFillCutFaces"] = DetectorView.CanFillCutFaces, ["labels"] = DetectorLabels.Enabled, ["labelsDrawn"] = DetectorLabels.LastDrawn.Count, ["labelHovered"] = DetectorLabels.Hovered,
                ["cutObjects"] = new JArray(DetectorViewOverlay.CutObjects().Select(c => new JObject { ["object"] = c.gameObject.name, ["on"] = c.enabled, ["acting"] = c.IsActing, ["radiusM"] = c.Radius })),
                ["exploded"] = view.Exploded, ["separation"] = view.Separation, ["explodeSide"] = view.ExplodeSide, ["explodeAxis"] = view.ExplodeAxis.ToString(), ["explodedAlong"] = "xyz"[view.ExplodeAxisResolved].ToString(),
                ["subsystems"] = renderer.Subsystems.Count(part => part.Solids > 0), ["moved"] = moved, ["largestOffsetCm"] = Math.Round(largest, 1),
                ["nestedLayers"] = central, ["partsBesideCentre"] = side.Count,
                ["besideCentreOrderBroken"] = orderBroken, ["besideCentreNewOverlaps"] = sideOverlaps,
                ["layerOffsets"] = layers,
            };
        }

        private static JToken ApplyZoom(string request)
        {
            if (string.IsNullOrEmpty(request)) return null;
            UnityEditor.SceneView view = UnityEditor.SceneView.lastActiveSceneView;
            if (view == null) return new JObject { ["error"] = "no Scene view is open" };
            UnityEngine.Camera camera = view.camera;
            if (request.Trim().ToLowerInvariant() == "check")
            {
                UnityEngine.Vector3 now = camera.WorldToViewportPoint(DetectorSceneInput.LastTarget);
                return new JObject
                {
                    ["targetViewportNow"] = new JArray(now.x, now.y), ["pixels"] = new JArray(camera.pixelWidth, camera.pixelHeight),
                    ["pivot"] = new JArray(view.pivot.x, view.pivot.y, view.pivot.z), ["size"] = view.size,
                };
            }
            string[] parts = request.Split(',');
            if (parts.Length != 3) return new JObject { ["error"] = "zoom needs 'x,y,factor' or 'check'" };
            var number = System.Globalization.CultureInfo.InvariantCulture;
            float x = float.Parse(parts[0], number), y = float.Parse(parts[1], number), factor = float.Parse(parts[2], number);
            float sizeBefore = view.size;
            DetectorSceneInput.ZoomAlong(view, camera.ViewportPointToRay(new UnityEngine.Vector3(x, y, 0)), factor);
            view.Repaint();
            UnityEngine.Vector3 target = DetectorSceneInput.LastTarget;
            return new JObject
            {
                ["pointerViewport"] = new JArray(x, y), ["onDetector"] = DetectorSceneInput.LastTargetOnDetector,
                ["targetWorld"] = new JArray(target.x, target.y, target.z),
                ["sizeBefore"] = sizeBefore, ["sizeAfter"] = view.size,
                ["note"] = "capture the Scene view, then call with zoom=check to see where the target is on screen",
            };
        }

        private static object Sections(JObject result, string section)
        {
            if (section == "all" || section == "renderers") result["renderers"] = RenderersSection();
            if (section == "all" || section == "toolchain") result["toolchain"] = ToolchainSection();
            if (section == "all" || section == "bridge") result["bridge"] = BridgeSection();
            if (section == "all" || section == "queue") result["queue"] = QueueSection();
            return result;
        }

        private static object Waiting(string what) =>
            new PendingResponse($"{what} ({(DateTime.UtcNow - job.Started).TotalSeconds:F0} s)", pollIntervalSeconds: 1.0);

        /// <summary>Moves the job as far as it can go without waiting; answers pending or the final result.</summary>
        private static object Advance()
        {
            if (job == null) return new ErrorResponse("No detector_inspect job is running (the editor may have reloaded its scripts; ask again).");
            try
            {
                // 1. Convert the geometry and show it.
                if (!string.IsNullOrEmpty(job.OpenFile))
                {
                    if (job.Conversion == null) job.Conversion = DetectorImport.BeginConvert(job.OpenFile, out job.Bundle, job.Segments);
                    if (!job.Conversion.IsCompleted) return Waiting("ROOT is converting the geometry");
                    BridgeResult converted = job.Conversion.Result;
                    bool usable = DetectorImport.CheckConversion(job.OpenFile, converted);
                    job.Result["opened"] = usable;
                    job.Result["convertSeconds"] = converted.Seconds;
                    if (!usable)
                    {
                        string error = converted.Error;
                        job = null;
                        return new ErrorResponse("Could not open the geometry: " + error);
                    }
                    DetectorImport.Show(job.Bundle, job.VisLevel);
                    job.OpenFile = null;
                }

                // 2. Compare what is drawn with ROOT's ray cast.
                if (!string.IsNullOrEmpty(job.Compare))
                {
                    if (job.Comparison == null)
                    {
                        ReferenceView view = BuildView(job.Compare, job.Region, job.Pixels, out DetectorRenderer renderer, out string problem);
                        if (view == null)
                        {
                            job = null;
                            return new ErrorResponse(problem);
                        }
                        if (!string.IsNullOrEmpty(job.CutDepth))
                            view.CutDepthCm = double.Parse(job.CutDepth, System.Globalization.CultureInfo.InvariantCulture);
                        job.Comparison = ReferenceComparison.Begin(renderer, view);
                    }
                    if (!job.Comparison.IsReady) return Waiting("ROOT is casting the reference rays");
                    job.Result["comparison"] = Describe(ReferenceComparison.Finish(job.Comparison, job.Diff), job.Compare, job.Comparison.Renderer);
                    job.Compare = null;
                }

                // 3. Run the bridge's own inspection of a geometry file.
                if (!string.IsNullOrEmpty(job.InspectFile))
                {
                    if (job.Inspection == null) job.Inspection = Toolchain.RunBridgeAsync("inspect", job.InspectFile);
                    if (!job.Inspection.IsCompleted) return Waiting("ROOT is inspecting the geometry");
                    job.Result["geometry"] = GeometrySection(job.Inspection.Result);
                    job.InspectFile = null;
                }

                object answer = Sections(job.Result, job.Section);
                job = null;
                return new SuccessResponse("RootView state", answer);
            }
            catch (Exception failure)
            {
                job = null;
                return new ErrorResponse($"detector_inspect failed: {failure.Message}");
            }
        }

        private static JToken ToolchainSection()
        {
            var tools = new JArray();
            foreach (Tool tool in Toolchain.Tools)
                tools.Add(new JObject
                {
                    ["key"] = tool.Key, ["found"] = tool.Found, ["path"] = tool.Path, ["version"] = tool.Version,
                    ["prefix"] = tool.Prefix, ["foundVia"] = tool.FoundVia, ["featureCount"] = tool.Features.Length,
                    ["required"] = tool.Required,
                });
            return new JObject
            {
                ["tools"] = tools,
                ["projectDirectory"] = Toolchain.ProjectDirectory,
                ["packageDirectory"] = Toolchain.PackageDirectory,
                ["settingsFile"] = ToolchainSettings.FilePath,
            };
        }

        private static JToken BridgeSection()
        {
            var bridge = new JObject { ["path"] = Toolchain.BridgePath, ["built"] = Toolchain.BridgeIsBuilt };
            Capabilities c = Toolchain.BridgeCapabilities;
            if (c != null)
            {
                bridge["version"] = c.BridgeVersion;
                bridge["protocol"] = c.Protocol;
                bridge["supportedProtocol"] = Capabilities.SupportedProtocol;
                bridge["rootLinked"] = c.RootLinkedVersion;
                bridge["rootRuntime"] = c.RootRuntimeVersion;
                bridge["features"] = new JArray(c.Features.OrderBy(f => f));
                bridge["commands"] = new JArray(c.Commands.OrderBy(f => f));
                bridge["problem"] = c.Problem;
            }
            return bridge;
        }

        private static JToken QueueSection()
        {
            PhysicsEvent e = EventQueue.Current;
            var counts = new JObject();
            foreach (ItemKind kind in Enum.GetValues(typeof(ItemKind)))
            {
                var perStage = new JObject { ["total"] = e.Count(kind) };
                foreach (Stage stage in Enum.GetValues(typeof(Stage))) perStage[stage.ToString()] = e.Count(kind, stage);
                counts[kind.ToString()] = perStage;
            }
            return new JObject
            {
                ["version"] = EventQueue.Version,
                ["clockNs"] = EventQueue.Clock,
                ["event"] = new JObject
                {
                    ["empty"] = e.IsEmpty, ["run"] = e.Header.Run, ["number"] = e.Header.Number, ["source"] = e.Header.Source,
                    ["timeMinNs"] = e.TimeMin, ["timeMaxNs"] = e.TimeMax, ["collections"] = new JArray(e.Collections), ["items"] = counts,
                },
                ["sinks"] = new JArray(EventQueue.All.Select(s => s.GetType().Name)),
                ["sources"] = new JArray(EventQueue.Sources.Select(s => s.Name)),
                ["quantities"] = Quantities.All.Count,
                ["player"] = new JObject
                {
                    ["events"] = EventPlayer.Events.Count, ["shown"] = EventPlayer.Index, ["playing"] = EventPlayer.Playing, ["progress"] = Math.Round(EventPlayer.Progress, 4),
                    ["loop"] = EventPlayer.Loop, ["oneAfterAnother"] = EventPlayer.Continuous, ["playsInSeconds"] = EventPlayer.Duration, ["speed"] = EventPlayer.Speed,
                    ["list"] = new JArray(EventPlayer.Events.Select(EventPlayer.Describe)),
                },
                ["filter"] = new JObject
                {
                    ["open"] = EventFilter.Current.IsOpen, ["passing"] = EventFilter.Current.CountPassing(e), ["of"] = e.Particles.Count,
                    ["selection"] = EventFilter.Current.Selection, ["selectionError"] = EventFilter.Current.SelectionError,
                    ["positive"] = EventFilter.Current.Positive, ["negative"] = EventFilter.Current.Negative, ["neutral"] = EventFilter.Current.Neutral,
                    ["hiddenPdg"] = new JArray(EventFilter.Current.HiddenPdg),
                    ["ranges"] = new JArray(EventFilter.Current.Ranges.Where(r => r != null && r.On).Select(r => $"{r.Min} <= {r.Quantity} <= {r.Max}")),
                },
                ["layers"] = new JArray(TrackLayer.All.Where(l => l != null).Select(l => new JObject
                {
                    ["tracks"] = l.Tracks, ["points"] = l.Points, ["filtered"] = l.Filtered, ["hiddenByStyle"] = l.Hidden, ["wholeTracks"] = l.WholeTracks,
                })),
                ["style"] = ParticleStyleTable.Current.Name,
                ["field"] = new JObject
                {
                    ["source"] = FieldTools.Settings.Source.ToString(), ["description"] = FieldTools.Current.Description, ["problem"] = FieldTools.Problem,
                    ["summary"] = FieldTools.Summary(), ["shown"] = FieldTools.Settings.Show, ["drawn"] = FieldTools.VolumeOnDetector()?.Drawn,
                },
            };
        }

        private static ReferenceView BuildView(string direction, string region, int pixels, out DetectorRenderer renderer, out string problem)
        {
            renderer = DetectorRenderer.All.Count > 0 ? DetectorRenderer.All[0] : null;
            problem = null;
            if (renderer == null)
            {
                problem = "No detector is shown, so there is nothing to compare.";
                return null;
            }
            Vec3 min = renderer.LastReport.DetectorMin, max = renderer.LastReport.DetectorMax;
            if (!string.IsNullOrEmpty(region))
            {
                string[] parts = region.Split(',');
                if (parts.Length != 6)
                {
                    problem = "region needs six numbers: xmin,ymin,zmin,xmax,ymax,zmax";
                    return null;
                }
                var n = parts.Select(p => double.Parse(p, System.Globalization.CultureInfo.InvariantCulture)).ToArray();
                min = new Vec3(n[0], n[1], n[2]);
                max = new Vec3(n[3], n[4], n[5]);
            }
            Vec3 dir, up = new Vec3(0, 1, 0);
            switch (direction)
            {
                case "front": dir = new Vec3(0, 0, -1); break;
                case "back": dir = new Vec3(0, 0, 1); break;
                case "side": dir = new Vec3(-1, 0, 0); break;
                case "top": dir = new Vec3(0, -1, 0); up = new Vec3(0, 0, 1); break;
                case "iso": dir = new Vec3(-1, -0.6, -1); break;
                default:
                    problem = "compare must be front, back, side, top or iso";
                    return null;
            }
            return ReferenceView.Around(min, max, dir, up, pixels);
        }

        private static JToken Describe(ComparisonResult c, string direction, DetectorRenderer renderer)
        {
            var disagreeing = new JArray();
            foreach (var entry in c.DisagreeingVolumes.Take(8))
                disagreeing.Add(new JObject { ["volume"] = entry.Key, ["pixels"] = entry.Value });
            return new JObject
            {
                ["interiorDisagreements"] = c.InteriorDisagreements, ["edgePixels"] = c.EdgePixels,
                ["disagreeingVolumes"] = disagreeing,
                ["notComparablePixels"] = c.NotComparable, ["notComparableVolumes"] = new JArray(c.NotComparableVolumes),
                ["error"] = c.Error, ["view"] = direction, ["visLevel"] = renderer != null ? renderer.VisLevel : -1, ["pixels"] = new JArray(c.PixelsX, c.PixelsY),
                ["silhouetteIoU"] = c.SilhouetteIoU, ["rootHits"] = c.RootHits, ["unityHits"] = c.UnityHits,
                ["onlyRoot"] = c.OnlyRoot, ["onlyUnity"] = c.OnlyUnity,
                ["medianAbsDepthCm"] = c.MedianAbsDepthCm, ["p95AbsDepthCm"] = c.P95AbsDepthCm, ["rmsDepthCm"] = c.RmsDepthCm,
                ["withinTolerance"] = c.WithinTolerance, ["toleranceCm"] = c.ToleranceCm, ["normalsFacing"] = c.NormalsFacing,
                ["unityNearer"] = c.UnityNearer, ["unityNearerMedianCm"] = c.UnityNearerMedianCm,
                ["rootNearer"] = c.RootNearer, ["rootNearerMedianCm"] = c.RootNearerMedianCm,
                ["rootSeconds"] = c.RootSeconds, ["unitySeconds"] = c.UnitySeconds, ["diffImage"] = c.DiffImage,
                ["sectional"] = c.Sectional,
                ["cutFacePixels"] = c.Sectional ? new JObject { ["root"] = c.CutFaceRoot, ["unity"] = c.CutFaceUnity, ["both"] = c.CutFaceBoth } : null,
                ["innerSurfacePixels"] = c.Sectional ? c.InnerSurfacePixels : (JToken)null,
            };
        }

        private static JToken RenderersSection()
        {
            var list = new JArray();
            foreach (DetectorRenderer renderer in DetectorRenderer.All)
            {
                DetectorRenderer.Report r = renderer.LastReport;
                var entry = new JObject
                {
                    ["object"] = renderer.gameObject.name, ["bundle"] = renderer.BundlePath, ["loaded"] = r.Loaded, ["error"] = r.Error,
                    ["visLevel"] = r.VisLevel, ["nodesVisited"] = r.NodesVisited, ["solidsDrawn"] = r.SolidsDrawn,
                    ["triangles"] = r.Triangles, ["vertices"] = r.Vertices, ["meshes"] = r.Meshes, ["colours"] = r.Colours, ["colourSource"] = r.ColourSource.ToString(),
                    ["budgetReached"] = r.BudgetReached, ["seconds"] = r.Seconds,
                    ["detectorMinCm"] = new JArray(r.DetectorMin.X, r.DetectorMin.Y, r.DetectorMin.Z),
                    ["detectorMaxCm"] = new JArray(r.DetectorMax.X, r.DetectorMax.Y, r.DetectorMax.Z),
                    ["worldCentreM"] = new JArray(r.WorldBounds.center.x, r.WorldBounds.center.y, r.WorldBounds.center.z),
                    ["worldSizeM"] = new JArray(r.WorldBounds.size.x, r.WorldBounds.size.y, r.WorldBounds.size.z),
                };
                if (renderer.Bundle != null)
                {
                    entry["placedNodesInBundle"] = renderer.Bundle.PlacedNodeCount;
                    entry["maxDepthInBundle"] = renderer.Bundle.MaxDepth;
                    entry["rootVersion"] = renderer.Bundle.RootVersion;
                }
                list.Add(entry);
            }
            return list;
        }

        private static JToken GeometrySection(BridgeResult run)
        {
            var geometry = new JObject { ["ok"] = run.Ok, ["seconds"] = run.Seconds, ["error"] = run.Error, ["rootErrors"] = run.RootErrors };
            if (run.RootMessages.Count > 0) geometry["rootMessages"] = new JArray(run.RootMessages);
            if (run.Ok)
            {
                geometry["counts"] = run.Json["counts"];
                geometry["lengthUnit"] = run.Json["lengthUnit"];
                var meshes = (JObject)run.Json["meshes"].DeepClone();
                meshes.Remove("worst");
                geometry["meshes"] = meshes;
            }
            return geometry;
        }
    }
}
