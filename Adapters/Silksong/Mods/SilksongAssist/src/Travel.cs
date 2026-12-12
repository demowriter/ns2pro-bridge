using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using GlobalEnums;
using UnityEngine;
using UnityEngine.AddressableAssets;
using UnityEngine.ResourceManagement.ResourceProviders;

namespace SilkAssist
{
    public sealed partial class Assist
    {
        private sealed class Room
        {
            internal string Name, Zone;
            internal string[] Gates;
            internal bool Visited => GameManager.UnsafeInstance?.playerData?.scenesVisited?.Contains(Name) == true;
        }

        private sealed class Destination
        {
            internal readonly string Scene, Gate;
            internal readonly Vector2? Point;
            internal Destination(string scene, string gate, Vector2? point = null)
            {
                Scene = scene;
                Gate = gate;
                Point = point;
            }
        }

        private readonly List<Room> rooms = new List<Room>();
        private readonly List<Room> results = new List<Room>();
        private readonly List<string> zones = new List<string>();
        private readonly Collider2D[] overlaps = new Collider2D[1];
        private Destination mark, previous, pending;
        private float travelDeadline;
        private int selection, gateIndex, zoneIndex, page;
        private string search = "";
        private bool visitedOnly, atlasOpen;
        private const int PageLength = 7;

        private void ClearTravel()
        {
            rooms.Clear();
            results.Clear();
            zones.Clear();
            mark = previous = pending = null;
            search = "";
            selection = gateIndex = zoneIndex = page = 0;
            visitedOnly = atlasOpen = false;
        }

        private static int GateRank(string gate)
        {
            if (string.IsNullOrWhiteSpace(gate)) return 9;
            string stem = gate.TrimEnd('0','1','2','3','4','5','6','7','8','9');
            switch (stem.ToLowerInvariant())
            {
                case "left": case "right": return 0;
                case "door": return 1;
                case "top": case "bot": case "bottom": return 2;
                default: return 9; // Special cinematics, scripted events and arrival-only triggers
            }
        }

        private static bool HasSceneAsset(string scene)
        {
            foreach (var locator in Addressables.ResourceLocators)
                if (locator.Locate("Scenes/" + scene, typeof(SceneInstance), out var matches)
                    && matches != null && matches.Count > 0) return true;
            return false;
        }

        private void LoadRooms()
        {
            if (rooms.Count > 0) return;
            var entries = SceneTeleportMap.GetTeleportMap();
            if (entries == null) return;
            var labels = new Dictionary<MapZone, string>();
            foreach (var pair in entries)
            {
                var data = pair.Value;
                string scene = pair.Key;
                if (data?.TransitionGates == null || data.MapZone == MapZone.TEST_AREA ||
                    string.IsNullOrEmpty(scene) || WorldInfo.NameLooksLikeAdditiveLoadScene(scene) ||
                    WorldInfo.MenuScenes.Contains(scene) || WorldInfo.NonGameplayScenes.Contains(scene)) continue;
                var gates = data.TransitionGates.Where(g => GateRank(g) < 9).Distinct()
                    .OrderBy(GateRank).ThenBy(g => g, StringComparer.OrdinalIgnoreCase).ToArray();
                if (gates.Length == 0 || !HasSceneAsset(scene)) continue;
                if (!labels.TryGetValue(data.MapZone, out var label))
                {
                    label = GameManager.GetFormattedMapZoneStringV2(data.MapZone);
                    if (string.IsNullOrWhiteSpace(label) || label.Contains("#!#")) label = data.MapZone.ToString();
                    labels[data.MapZone] = label;
                }
                rooms.Add(new Room { Name = scene, Zone = label, Gates = gates });
            }
            rooms.Sort((a,b) => StringComparer.OrdinalIgnoreCase.Compare(a.Name,b.Name));
            zones.Clear();
            zones.Add("所有区域");
            zones.AddRange(labels.OrderBy(x => x.Key).Select(x => x.Value).Distinct());
            Logger.LogInfo($"Indexed {rooms.Count} rooms with standard gates in {zones.Count - 1} areas.");
        }

        private void FilterRooms()
        {
            results.Clear();
            string term = search.Trim();
            foreach (var room in rooms)
            {
                if (zoneIndex != 0 && room.Zone != zones[zoneIndex]) continue;
                if (visitedOnly && !room.Visited) continue;
                if (term.Length > 0 && room.Name.IndexOf(term, StringComparison.OrdinalIgnoreCase) < 0 &&
                    room.Zone.IndexOf(term, StringComparison.OrdinalIgnoreCase) < 0) continue;
                results.Add(room);
            }
            selection = -1;
            page = gateIndex = 0;
        }

        private void ToggleAtlas()
        {
            if (!Has(Feature.Travel)) { Say("先按 F5 开启任意传送"); return; }
            atlasOpen = !atlasOpen;
            if (!atlasOpen) return;
            LoadRooms();
            if (rooms.Count == 0)
            {
                atlasOpen = false;
                Say("当前版本没有可读取的普通房间入口");
                return;
            }
            FilterRooms();
        }

        private static bool CanTravel(GameManager gm, HeroController h) =>
            gm && h && gm.GameState == GameState.PLAYING && !gm.isPaused && !gm.IsInSceneTransition &&
            gm.HasFinishedEnteringScene && !gm.RespawningHero && h.isHeroInPosition && !h.BlockSceneTransition &&
            h.cState != null && !h.cState.dead && !h.cState.superDashing && !h.cState.isHarpoonDashing &&
            !h.cState.wallClinging && !h.cState.wallSliding && h.CanTakeControl() &&
            h.playerData != null && h.playerData.health > 0 && !h.playerData.atBench &&
            !h.playerData.isInventoryOpen && gm.IsGameplayScene();

        private bool ReadyToWarp()
        {
            if (!Has(Feature.Travel)) { Say("先按 F5 开启任意传送"); return false; }
            if (pending != null) { Say("正在前往 " + pending.Scene); return false; }
            if (CanTravel(GameManager.UnsafeInstance, HeroController.UnsafeInstance)) return true;
            Say("请在角色可自由行动时传送");
            return false;
        }

        private static Destination Here()
        {
            var gm = GameManager.UnsafeInstance;
            return new Destination(gm.sceneName, gm.entryGateName,
                (Vector2)HeroController.UnsafeInstance.gameObject.transform.position);
        }

        private void SaveMark()
        {
            mark = Here();
            Say("已标记 " + mark.Scene + "   ·   F7 返回");
        }

        private void WarpCursor(Vector3 screenPoint)
        {
            if (!ReadyToWarp()) return;
            var cameras = GameCameras.SilentInstance;
            var cam = cameras ? cameras.mainCamera : Camera.main;
            if (!cam || !cam.pixelRect.Contains(screenPoint)) { Say("请在游戏画面内选择落点"); return; }
            var ray = cam.ScreenPointToRay(screenPoint);
            var plane = new Plane(Vector3.forward, HeroController.UnsafeInstance.gameObject.transform.position);
            if (plane.Raycast(ray, out float distance)) WarpPoint(ray.GetPoint(distance));
        }

        private void WarpPoint(Vector2 point)
        {
            var origin = Here();
            if (!MoveHere(point)) { Say("落点在墙内或房间外，请换一个位置"); return; }
            previous = origin;
            SetPanel(false);
            Say("已传送   ·   F8 返回上个位置", 1.8f);
        }

        private bool MoveHere(Vector2 point)
        {
            var gm = GameManager.UnsafeInstance;
            var h = HeroController.UnsafeInstance;
            var body = h.GetComponent<Rigidbody2D>();
            var collider = h.GetComponent<Collider2D>();
            if (!body || !collider || !collider.enabled) return false;
            var t = h.gameObject.transform;
            var offset = (Vector2)t.TransformVector(collider.offset);
            Vector2 size = h.Bounds.size;
            if (size.x <= 0 || size.y <= 0) return false;
            var filter = new ContactFilter2D { useTriggers = false };
            filter.SetLayerMask(HeroController.GROUND_LAYERS);
            // Try a small upward correction when the pointer is touching a floor.
            for (int i = 0; i <= 8; i++)
            {
                var pos = point + Vector2.up * (0.25f * i);
                var center = pos + offset;
                if (!(center.x > size.x / 2f && center.x < gm.sceneWidth - size.x / 2f &&
                    center.y > size.y / 2f && center.y < gm.sceneHeight - size.y / 2f)) continue;
                if (Physics2D.OverlapBox(center, size * 0.97f, 0f, filter, overlaps) > 0) continue;
                h.CancelHeroJump();
                h.ResetVelocity();
                h.ResetHardLandingTimer();
                h.ResetAirMoves();
                body.position = pos;
                t.position = new Vector3(pos.x, pos.y, t.position.z);
                var history = h.PositionHistory;
                if (history != null) for (int j = 0; j < history.Length; j++) history[j] = pos;
                Physics2D.SyncTransforms();
                if (gm.cameraCtrl) gm.cameraCtrl.PositionToHeroInstant(true);
                return true;
            }
            return false;
        }

        private void GoTo(Destination target, string missing)
        {
            if (target == null) { Say(missing); return; }
            var gm = GameManager.UnsafeInstance;
            if (target.Scene == gm.sceneName)
            {
                if (target.Point.HasValue) WarpPoint(target.Point.Value);
                else Say("已在这个房间，可用坐标或 Ctrl + 右键选点");
                return;
            }
            LoadRooms();
            var room = rooms.Find(r => r.Name == target.Scene);
            if (room == null) { Say("该房间没有可用的普通入口"); return; }
            string gate = room.Gates.Contains(target.Gate) ? target.Gate : room.Gates[0];
            var origin = Here();
            var hero = HeroController.UnsafeInstance;
            SetPanel(false);
            try
            {
                hero.ResetSceneExitedStates();
                hero.IgnoreInput();
                pending = target;
                travelDeadline = Time.unscaledTime + 35f;
                gm.BeginSceneTransition(new GameManager.SceneLoadInfo
                {
                    SceneName = room.Name, EntryGateName = gate, EntrySkip = true,
                    Visualization = GameManager.SceneLoadVisualizations.Default,
                    WaitForSceneTransitionCameraFade = true
                });
                previous = origin;
                Say("正在前往  " + room.Zone + "  /  " + room.Name);
            }
            catch (Exception ex)
            {
                pending = null;
                if (!gm.IsInSceneTransition) hero.AcceptInput();
                Logger.LogError(ex);
                Say("无法开始传送，请查看 BepInEx 日志");
            }
        }

        private void FinishTravel(GameManager gm, HeroController hero)
        {
            if (Time.unscaledTime > travelDeadline)
            {
                pending = null;
                Say("等待进入房间超时，已取消后续定位");
                return;
            }
            if (!CanTravel(gm, hero)) return;
            var target = pending;
            pending = null;
            if (gm.sceneName != target.Scene) { Say("游戏已切换场景，取消后续定位"); return; }
            if (target.Point.HasValue && !MoveHere(target.Point.Value))
                Say("落点已被遮挡，已留在房间入口");
            else Say("已到达 " + target.Scene + "   ·   F8 原路返回");
        }

        private void WarpCoordinates()
        {
            if (!ReadyToWarp()) return;
            if (!float.TryParse(xInput, NumberStyles.Float, CultureInfo.InvariantCulture, out float x) ||
                !float.TryParse(yInput, NumberStyles.Float, CultureInfo.InvariantCulture, out float y) ||
                float.IsNaN(x) || float.IsNaN(y) || float.IsInfinity(x) || float.IsInfinity(y))
            { Say("请填写有效的 X 和 Y 坐标"); return; }
            WarpPoint(new Vector2(x, y));
        }
    }
}
