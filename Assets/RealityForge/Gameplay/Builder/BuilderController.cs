using System;
using System.Collections.Generic;
using RealityForge.Core;
using RealityForge.Interaction;
using RealityForge.PhysicsProxies;
using RealityForge.WorldModel;
using UnityEngine;

namespace RealityForge.Gameplay.Builder
{
    /// <summary>
    /// Free Builder (S4-T01, PROJECT_SPEC.md section 2.7): place, select, move, rotate, scale, duplicate and delete
    /// virtual props, bind them to tracked real objects and drop balls and crates on the real world's proxies.
    /// It uses only shared APIs: gestures from IInteractionInput, surfaces from IPlaneProvider and the proxy
    /// colliders, real objects from IRealityWorld and binding from IBindingService. Every action is a public method,
    /// so the buttons, the gestures and the tests all go through the same code.
    /// </summary>
    [DefaultExecutionOrder(90)]
    public sealed class BuilderController : MonoBehaviour
    {
        /// <summary>Most props at once, to keep the scene within the phone's budget.</summary>
        public const int MaxProps = 40;

        /// <summary>Most balls and crates at once. Placing one more removes the oldest.</summary>
        public const int MaxDynamic = 12;

        /// <summary>Balls and crates start this far above the point tapped, so they visibly fall onto it.</summary>
        public const float DropHeight = 0.2f;

        /// <summary>How far from a prop a tap may land and still select it, in points (pixels at 160 dpi).</summary>
        const float PickRadiusPoints = 48f;

        /// <summary>Anything that falls this far below the camera has left the desk for good.</summary>
        const float FallLimit = 20f;

        const float RayLength = 10f;

        [SerializeField] PropCatalog _catalog;
        [SerializeField] ProxyManager _proxies;
        [SerializeField] Material _selectionMaterial;
        [SerializeField] Material _lineMaterial;

        readonly List<PlacedProp> _props = new List<PlacedProp>(MaxProps);
        readonly List<PlacedProp> _scratch = new List<PlacedProp>(MaxProps);
        readonly List<Vector3> _screenPoints = new List<Vector3>(MaxProps);
        readonly RaycastHit[] _hits = new RaycastHit[16];

        IInteractionInput _input;
        IBindingService _bindings;
        BuilderSaveSlots _saves;
        string _saveDirectory;
        int _nextInstance = 1;
        PlacedProp _selected;
        PropDefinition _armed;
        PlacedProp _drag;
        int _dragBoundTo = -1;
        Vector3 _dragOffset;
        GameObject _selectionMarker;
        WorldAxes _axes;
        string _hint = string.Empty;

        /// <summary>Raised after anything the UI shows has changed.</summary>
        public event Action Changed;

        public PropCatalog Catalog => _catalog;
        public IReadOnlyList<PlacedProp> Props => _props;
        public PlacedProp Selected => _selected;

        /// <summary>The palette entry the next tap on a surface places, or null.</summary>
        public PropDefinition Armed => _armed;

        /// <summary>One line telling the player what to do next or what just happened.</summary>
        public string Hint => _hint;

        public bool AxesVisible => _axes != null && _axes.gameObject.activeSelf;
        public bool ProxiesVisible => _proxies != null && _proxies.Settings.ShowDebug;
        public bool StatusVisible => Get<SettingsService>()?.Current.debugOverlayEnabled ?? false;
        public AiVisionMode AiVision => Get<SettingsService>()?.Current.aiVisionMode ?? AiVisionMode.Off;

        /// <summary>For tests and generators: sets what the scene would otherwise serialize. Call before enabling.</summary>
        public void Configure(PropCatalog catalog, ProxyManager proxies = null, Material selectionMaterial = null, Material lineMaterial = null)
        {
            _catalog = catalog;
            _proxies = proxies;
            _selectionMaterial = selectionMaterial;
            _lineMaterial = lineMaterial;
        }

        void OnEnable()
        {
            _hint = DefaultHint();
            ConnectInput();
        }

        void OnDisable()
        {
            if (_input != null) _input.Gesture -= OnGesture;
            _input = null;
            Clear();
            if (_bindings != null) _bindings.BindingEnded -= OnBindingEnded;
            _bindings = null;
            if (_selectionMarker != null) Destroy(_selectionMarker);
            if (_axes != null) Destroy(_axes.gameObject);
            _selectionMarker = null;
            _axes = null;
        }

        void LateUpdate()
        {
            ConnectInput();
            ConnectBindings();
            if (_drag != null && !Playing) EndDrag();

            RemoveFallen();
            UpdateGizmos();
            UpdateSelectionMarker();
            if (AxesVisible) _axes.SetOrigin(Get<IRealityWorld>()?.GetPrimarySurface()?.Center ?? Vector3.zero);
        }

        // ---- Palette and placement ----

        /// <summary>Picks a palette entry; the next tap on a surface places it. Picking the same entry again cancels.</summary>
        public void Arm(PropDefinition definition)
        {
            _armed = definition == null || ReferenceEquals(definition, _armed) ? null : definition;
            if (_armed != null) _selected = null;
            SetHint(_armed != null ? $"Tap the {PlaySpace.Surface} or a real object to place the {_armed.DisplayName.ToLowerInvariant()}." : DefaultHint());
        }

        /// <summary>Places the armed prop where the screen point meets a surface. One placement per pick.</summary>
        public bool TryPlaceAtScreen(Vector2 screenPoint)
        {
            if (_armed == null) return false;
            if (!TrySurfaceAt(screenPoint, null, out var point))
            {
                SetHint($"No surface there yet. Scan the {PlaySpace.Surface} slowly, then tap it.");
                return false;
            }

            var definition = _armed;
            var prop = PlaceAt(definition, point, FacingCamera(point));
            if (prop == null) return false;
            _armed = null;
            Select(prop);
            return true;
        }

        /// <summary>
        /// Creates a prop standing at the point, turned to the heading. Balls and crates start above it and fall.
        /// Returns null when the scene is full.
        /// </summary>
        public PlacedProp PlaceAt(PropDefinition definition, Vector3 position, float yaw, float scale = 1f) => Spawn(definition, position, yaw, scale, drop: true);

        /// <summary>Creates a prop. With drop, balls and crates start above the point; a restored save puts them back exactly.</summary>
        PlacedProp Spawn(PropDefinition definition, Vector3 position, float yaw, float scale, bool drop)
        {
            if (definition == null) return null;
            if (_props.Count >= MaxProps)
            {
                SetHint($"The scene is full ({MaxProps} props). Delete some first.");
                return null;
            }

            if (definition.Dynamic)
            {
                TrimDynamic(MaxDynamic - 1);
                if (drop) position += Vector3.up * DropHeight;
            }

            var rotation = Quaternion.Euler(0f, BuilderEdits.WrapYaw(yaw), 0f);
            var go = definition.Prefab != null ? Instantiate(definition.Prefab, position, rotation, transform) : Fallback(definition, position, rotation);
            go.name = definition.Id + "#" + _nextInstance;

            var prop = go.GetComponent<PlacedProp>();
            if (prop == null) prop = go.AddComponent<PlacedProp>();
            prop.Definition = definition;
            prop.InstanceId = _nextInstance++;
            prop.BaseScale = go.transform.localScale;
            prop.Colliders = go.GetComponentsInChildren<Collider>(true);
            prop.Body = go.GetComponent<Rigidbody>();
            prop.Gizmo = CreateGizmo(go.transform);
            prop.ApplyScale(Mathf.Clamp(scale, definition.MinScale, definition.MaxScale));

            _props.Add(prop);
            Log.Info(LogCategory.Game, $"builder placed {go.name} at {position.ToString("F2")}");
            Sounds.Play(SoundId.Place);
            Changed?.Invoke();
            return prop;
        }

        // ---- Selection ----

        public void Select(PlacedProp prop)
        {
            if (prop != null && !_props.Contains(prop)) return;
            _selected = prop;
            if (prop != null) _armed = null;
            SetHint(DefaultHint());
        }

        public void Deselect() => Select(null);

        /// <summary>The prop under the screen point, or the nearest one within a finger's width of it.</summary>
        public PlacedProp PickProp(Vector2 screenPoint)
        {
            var cam = ViewCamera();
            if (cam == null) return null;

            var n = Physics.RaycastNonAlloc(cam.ScreenPointToRay(screenPoint), _hits, RayLength, PhysicsLayers.VirtualMask, QueryTriggerInteraction.Ignore);
            PlacedProp best = null;
            var bestDistance = float.MaxValue;
            for (var i = 0; i < n; i++)
            {
                var prop = _hits[i].collider.GetComponentInParent<PlacedProp>();
                if (prop == null || !_props.Contains(prop) || _hits[i].distance >= bestDistance) continue;
                best = prop;
                bestDistance = _hits[i].distance;
            }

            if (best != null) return best;

            _screenPoints.Clear();
            foreach (var p in _props) _screenPoints.Add(cam.WorldToScreenPoint(Center(p)));
            var dpi = Screen.dpi;
            var radius = PickRadiusPoints * (dpi > 1f ? dpi / 160f : 1f);
            var index = BuilderEdits.NearestOnScreen(_screenPoints, screenPoint, radius);
            return index >= 0 ? _props[index] : null;
        }

        // ---- Edits on the selected prop ----

        /// <summary>Moves the selected prop to a point; a bound prop keeps riding on its object from there.</summary>
        public bool MoveSelectedTo(Vector3 position)
        {
            if (_selected == null) return false;
            _selected.transform.position = position;
            WakeAndRebind(_selected);
            Changed?.Invoke();
            return true;
        }

        /// <summary>Turns the selected prop by degrees, clockwise seen from above.</summary>
        public void RotateSelected(float degrees)
        {
            if (_selected == null) return;
            SetYaw(_selected, _selected.Yaw + degrees);
        }

        /// <summary>A two-finger twist: counter-clockwise on screen turns the prop counter-clockwise seen from above.</summary>
        public void TwistSelected(float screenDegrees)
        {
            if (_selected == null) return;
            SetYaw(_selected, BuilderEdits.ApplyTwist(_selected.Yaw, screenDegrees));
        }

        /// <summary>Multiplies the selected prop's size by the ratio, within its limits.</summary>
        public void ScaleSelected(float ratio)
        {
            if (_selected == null) return;
            var d = _selected.Definition;
            _selected.ApplyScale(BuilderEdits.ApplyPinch(_selected.Scale, ratio, d.MinScale, d.MaxScale));
            Changed?.Invoke();
        }

        /// <summary>The bigger (+1) and smaller (-1) buttons.</summary>
        public void StepScaleSelected(int direction)
        {
            if (_selected == null) return;
            var d = _selected.Definition;
            _selected.ApplyScale(BuilderEdits.StepScale(_selected.Scale, direction, d.MinScale, d.MaxScale));
            Changed?.Invoke();
        }

        /// <summary>The nudge buttons: one centimetre left, right, away from or toward the camera, along the desk.</summary>
        public void Nudge(NudgeDirection direction)
        {
            if (_selected == null) return;
            var cam = ViewCamera();
            var forward = cam != null ? cam.transform.forward : Vector3.forward;
            var right = cam != null ? cam.transform.right : Vector3.right;
            _selected.transform.position += BuilderEdits.NudgeVector(forward, right, direction) * BuilderEdits.NudgeStep;
            WakeAndRebind(_selected);
            Changed?.Invoke();
        }

        /// <summary>Copies the selected prop beside itself and selects the copy. The copy is not bound.</summary>
        public PlacedProp DuplicateSelected()
        {
            if (_selected == null) return null;
            var original = _selected;
            var cam = ViewCamera();
            var offset = BuilderEdits.DuplicateOffset(cam != null ? cam.transform.right : Vector3.right, original.Definition.Size, original.Scale);
            var position = original.transform.position + offset;
            if (original.Definition.Dynamic) position -= Vector3.up * DropHeight;
            var copy = PlaceAt(original.Definition, position, original.Yaw, original.Scale);
            if (copy == null) return null;
            Select(copy);
            if (original.IsBound) SetHint($"Copied the {copy.DisplayName.ToLowerInvariant()}. The copy is not bound; tap Bind to attach it.");
            return copy;
        }

        public void DeleteSelected() => Delete(_selected);

        /// <summary>Removes a prop and its binding.</summary>
        public void Delete(PlacedProp prop)
        {
            if (prop == null || !_props.Contains(prop)) return;
            Remove(prop);
            SetHint(DefaultHint());
        }

        /// <summary>Removes every prop and binding. AR, the real objects and their proxies stay.</summary>
        public void ResetScene()
        {
            Clear();
            Log.Info(LogCategory.Game, "builder scene reset");
            SetHint("Scene cleared. " + DefaultHint());
        }

        // ---- Binding ----

        /// <summary>Attaches the selected prop to the tracked real object it stands on or next to.</summary>
        public bool BindSelected()
        {
            var prop = _selected;
            if (prop == null) return false;
            if (!prop.Definition.Bindable)
            {
                SetHint($"A {prop.DisplayName.ToLowerInvariant()} rolls freely; it cannot be bound.");
                return false;
            }

            var world = Get<IRealityWorld>();
            var target = world != null ? BuilderEdits.PickBindTarget(world.Objects, prop.transform.position) : -1;
            if (target < 0 || !Bind(prop, target))
            {
                SetHint($"No tracked real object near the {prop.DisplayName.ToLowerInvariant()}. Put it on or next to one, then tap Bind.");
                return false;
            }

            SetHint(DefaultHint());
            return true;
        }

        public bool UnbindSelected()
        {
            if (_selected == null || !_selected.IsBound) return false;
            Unbind(_selected);
            SetHint($"The {_selected.DisplayName.ToLowerInvariant()} stays here now.");
            return true;
        }

        /// <summary>Label of the real object a prop rides on, or null.</summary>
        public string BoundLabel(PlacedProp prop)
        {
            var world = Get<IRealityWorld>();
            return prop != null && prop.IsBound && world != null && world.TryGetObject(prop.BoundEntityId, out var e) ? e.Label : null;
        }

        bool Bind(PlacedProp prop, int entityId)
        {
            var bindings = Get<IBindingService>();
            if (bindings == null) return false;
            ConnectBindings();

            // Replacing an existing binding raises BindingEnded(Unbound) first, so the new ID is set afterwards.
            if (bindings.BindVirtualToReal(entityId, prop.transform, BindingOptions.Default) == null) return false;
            prop.BoundEntityId = entityId;
            prop.MissingBindingLabel = null;
            prop.PendingBinding = null;
            Log.Info(LogCategory.Game, $"builder bound {prop.name} to entity {entityId}");
            Changed?.Invoke();
            return true;
        }

        void Unbind(PlacedProp prop)
        {
            if (!prop.IsBound) return;
            Get<IBindingService>()?.Unbind(prop.transform);
            prop.BoundEntityId = -1;
            prop.Gizmo?.Hide();
            Log.Info(LogCategory.Game, $"builder unbound {prop.name}");
            Changed?.Invoke();
        }

        /// <summary>The binding service ended a binding on its own: the object was forgotten or the binding detached.</summary>
        void OnBindingEnded(Binding binding, BindingEndReason reason)
        {
            if (reason == BindingEndReason.Unbound) return;
            foreach (var prop in _props)
            {
                if (prop == null || prop.transform != binding.Target || !prop.IsBound) continue;
                prop.BoundEntityId = -1;
                prop.Gizmo?.Hide();
                Log.Info(LogCategory.Game, $"builder binding of {prop.name} ended: {reason}");
                if (reason != BindingEndReason.Shutdown)
                    SetHint($"The real object under the {prop.DisplayName.ToLowerInvariant()} was lost, so it stays where it is.");
                Changed?.Invoke();
                return;
            }
        }

        // ---- Save and load (S4-T02) ----

        /// <summary>The save slots. Created on first use, in the app's private storage unless tests chose a folder.</summary>
        public BuilderSaveSlots Saves => _saves ??= new BuilderSaveSlots(_saveDirectory ?? BuilderSaveSlots.DefaultDirectory);

        /// <summary>For tests: keep saves in this folder instead of the app's private storage. Call before saving.</summary>
        public void ConfigureSaves(string directory)
        {
            _saveDirectory = directory;
            _saves = null;
        }

        /// <summary>Describes the current scene for saving. Bindings become descriptions, never live references.</summary>
        public BuilderSaveFile Capture(string name = null)
        {
            var file = new BuilderSaveFile { schemaVersion = BuilderSaveFile.CurrentSchema, name = BuilderSaveCodec.CleanName(name) };
            var world = Get<IRealityWorld>();
            var desk = world?.GetPrimarySurface();
            if (desk != null)
            {
                file.environment.hasDesk = true;
                file.environment.deskCenter = desk.Center;
                file.environment.deskSize = desk.Size;
            }

            file.settings.proxiesVisible = ProxiesVisible;
            file.settings.axesVisible = AxesVisible;

            var bindings = Get<IBindingService>();
            foreach (var prop in _props)
            {
                var saved = new SavedProp { id = prop.Definition.Id, position = prop.transform.position, yaw = prop.Yaw, scale = prop.Scale };
                if (prop.IsBound && bindings != null && world != null && bindings.TryGet(prop.transform, out var binding) &&
                    world.TryGetObject(binding.EntityId, out var entity))
                {
                    saved.binding = new SavedBinding
                    {
                        bound = true,
                        label = entity.Label ?? string.Empty,
                        role = RolesOf(entity),
                        objectPosition = entity.Position,
                        objectYaw = entity.Rotation.eulerAngles.y,
                        localPosition = binding.LocalPosition,
                        localYaw = binding.LocalRotation.eulerAngles.y,
                    };
                }
                else if (prop.PendingBinding != null)
                {
                    saved.binding = prop.PendingBinding;
                }

                file.props.Add(saved);
            }

            return file;
        }

        /// <summary>
        /// Replaces the scene with a saved one. Props that rode on a real object ride again on a tracked object with
        /// the same label; when none is tracked they load unbound and say so. When the desk does not match the save,
        /// the hint says a re-scan may be required.
        /// </summary>
        public BuilderRestoreReport Restore(BuilderSaveFile file)
        {
            var report = new BuilderRestoreReport();
            Clear();
            if (file == null) return report;

            var world = Get<IRealityWorld>();
            var desk = world?.GetPrimarySurface();
            var lift = 0f;
            if (file.environment != null && file.environment.hasDesk && desk != null)
            {
                // Height is the one thing AR measures reliably, so props are put back on the desk as it is now.
                lift = desk.Center.y - file.environment.deskCenter.y;
                var shift = desk.Center - file.environment.deskCenter;
                shift.y = 0f;
                report.RescanAdvised = Mathf.Abs(lift) > EnvironmentHeightTolerance || shift.magnitude > EnvironmentDistanceTolerance;
            }
            else
            {
                report.RescanAdvised = file.props.Count > 0;
            }

            if (_proxies != null && file.settings != null) _proxies.Settings.ShowDebug = file.settings.proxiesVisible;
            if (file.settings != null) SetAxes(file.settings.axesVisible);

            foreach (var saved in file.props)
            {
                var definition = _catalog != null ? _catalog.Find(saved.id) : null;
                if (definition == null)
                {
                    report.Skipped++;
                    continue;
                }

                var position = saved.position + Vector3.up * lift;
                var yaw = saved.yaw;
                var wantsBinding = saved.binding != null && saved.binding.bound && definition.Bindable;
                var target = wantsBinding ? FindByLabel(world, saved.binding.label, saved.binding.objectPosition + Vector3.up * lift) : -1;
                if (target >= 0 && world.TryGetObject(target, out var entity))
                {
                    BindingMath.Resolve(entity.Position, entity.Rotation, saved.binding.localPosition, Quaternion.Euler(0f, saved.binding.localYaw, 0f),
                        BindingOffsetMode.PositionAndRotation, out position, out var rotation);
                    yaw = rotation.eulerAngles.y;
                }

                var prop = Spawn(definition, position, yaw, saved.scale, drop: false);
                if (prop == null)
                {
                    report.Skipped++;
                    continue;
                }

                report.Placed++;
                if (!wantsBinding) continue;
                if (target >= 0 && Bind(prop, target))
                {
                    report.Reattached++;
                    continue;
                }

                prop.MissingBindingLabel = string.IsNullOrEmpty(saved.binding.label) ? "real object" : saved.binding.label;
                prop.PendingBinding = saved.binding;
                report.Unbound++;
            }

            Log.Info(LogCategory.Game, $"builder restored {report.Placed} props, reattached {report.Reattached}, unbound {report.Unbound}, skipped {report.Skipped}, rescan {report.RescanAdvised}");
            SetHint(report.Describe());
            return report;
        }

        /// <summary>Saves the scene to a slot. Keeps the slot's name when none is given. Returns true on success.</summary>
        public bool SaveToSlot(int slot, string name = null)
        {
            if (name == null)
            {
                var existing = Saves.Describe(slot);
                name = existing.CanLoad ? existing.Name : string.Empty;
            }

            var error = Saves.Save(slot, Capture(name));
            if (error != null)
            {
                SetHint(error);
                return false;
            }

            Log.Info(LogCategory.Game, $"builder saved {_props.Count} props to slot {slot}");
            SetHint($"Saved {_props.Count} props to {Saves.Describe(slot).Title}.");
            return true;
        }

        /// <summary>Loads a slot into the scene. A damaged, newer or empty slot changes nothing and says why.</summary>
        public bool LoadFromSlot(int slot)
        {
            var result = Saves.Load(slot);
            if (!result.Ok)
            {
                Log.Warning(LogCategory.Game, $"builder load of slot {slot} refused: {result.Status}");
                SetHint(result.Message);
                return false;
            }

            var report = Restore(result.File);
            if (result.Dropped > 0)
            {
                report.Skipped += result.Dropped;
                SetHint(report.Describe());
            }

            return true;
        }

        /// <summary>The tracked object with this label nearest the place it was saved at, or -1.</summary>
        static int FindByLabel(IRealityWorld world, string label, Vector3 near)
        {
            if (world == null || string.IsNullOrEmpty(label)) return -1;
            var best = -1;
            var bestDistance = float.MaxValue;
            foreach (var e in world.Objects)
            {
                if (e == null || (e.State != ObjectState.TrackedStatic && e.State != ObjectState.TrackedMoving)) continue;
                if (!string.Equals(e.Label, label, StringComparison.OrdinalIgnoreCase)) continue;
                var d = (e.Position - near).sqrMagnitude;
                if (d >= bestDistance) continue;
                best = e.StableId;
                bestDistance = d;
            }

            return best;
        }

        static string RolesOf(RealWorldObjectEntity entity)
        {
            if (entity.Tags.Count == 0) return string.Empty;
            var roles = new List<string>(entity.Tags);
            roles.Sort(StringComparer.Ordinal);
            return string.Join(",", roles);
        }

        /// <summary>A saved desk whose height differs by more than this, in meters, is not the same setup.</summary>
        const float EnvironmentHeightTolerance = 0.05f;

        /// <summary>A saved desk whose centre moved more than this, in meters, is not the same setup.</summary>
        const float EnvironmentDistanceTolerance = 0.5f;

        // ---- Demonstration toggles (none of them is needed to build) ----

        public void CycleAiVision()
        {
            var settings = Get<SettingsService>();
            if (settings == null) return;
            settings.Update(s => s.aiVisionMode = (AiVisionMode)(((int)s.aiVisionMode + 1) % 4));
            Changed?.Invoke();
        }

        public void ToggleProxies()
        {
            if (_proxies == null) return;
            _proxies.Settings.ShowDebug = !_proxies.Settings.ShowDebug;
            Changed?.Invoke();
        }

        public void ToggleAxes() => SetAxes(!AxesVisible);

        void SetAxes(bool visible)
        {
            if (visible && _axes == null) _axes = WorldAxes.Create(transform, _lineMaterial);
            else if (_axes != null) _axes.gameObject.SetActive(visible);
            Changed?.Invoke();
        }

        public void ToggleStatus()
        {
            var settings = Get<SettingsService>();
            if (settings == null) return;
            settings.Update(s => s.debugOverlayEnabled = !s.debugOverlayEnabled);
            Changed?.Invoke();
        }

        // ---- Gestures ----

        void OnGesture(InteractionEvent e)
        {
            if (!Playing) return;
            if (Services.Current.TryGet(out MarkingState marking) && marking.Active) return;
            switch (e.Kind)
            {
                case GestureKind.Select:
                    OnTap(e.Position);
                    break;
                case GestureKind.DragStart:
                    BeginDrag(e.Position);
                    break;
                case GestureKind.Drag:
                    ContinueDrag(e.Position);
                    break;
                case GestureKind.DragEnd:
                case GestureKind.Cancel:
                    EndDrag();
                    break;
                case GestureKind.Pinch:
                    ScaleSelected(e.Scale);
                    break;
                case GestureKind.Rotate:
                    TwistSelected(e.RotationDegrees);
                    break;
            }
        }

        void OnTap(Vector2 screenPoint)
        {
            if (_armed != null)
            {
                TryPlaceAtScreen(screenPoint);
                return;
            }

            Select(PickProp(screenPoint));
        }

        void BeginDrag(Vector2 screenPoint)
        {
            var prop = PickProp(screenPoint);
            if (prop == null) return;
            Select(prop);
            _drag = prop;
            prop.Dragging = true;

            // A bound prop would be pulled back to its object every frame, so it lets go while dragged.
            _dragBoundTo = prop.BoundEntityId;
            if (prop.IsBound) Unbind(prop);
            if (prop.Body != null && prop.Definition.Dynamic) prop.Body.isKinematic = true;

            _dragOffset = Vector3.zero;
            if (TrySurfaceAt(screenPoint, prop, out var point))
            {
                _dragOffset = prop.transform.position - point;
                _dragOffset.y = 0f;
            }
        }

        void ContinueDrag(Vector2 screenPoint)
        {
            if (_drag == null) return;
            if (TrySurfaceAt(screenPoint, _drag, out var point)) _drag.transform.position = point + _dragOffset;
        }

        void EndDrag()
        {
            var prop = _drag;
            _drag = null;
            if (prop == null) return;
            prop.Dragging = false;
            if (prop.Body != null && prop.Definition.Dynamic)
            {
                prop.Body.isKinematic = false;
                prop.Body.linearVelocity = Vector3.zero;
                prop.Body.angularVelocity = Vector3.zero;
            }

            var boundTo = _dragBoundTo;
            _dragBoundTo = -1;
            if (boundTo >= 0)
            {
                if (StillOn(prop, boundTo) && Bind(prop, boundTo)) SetHint(DefaultHint());
                else SetHint($"The {prop.DisplayName.ToLowerInvariant()} left its real object and is no longer bound.");
            }

            Changed?.Invoke();
        }

        // ---- Helpers ----

        bool Playing
        {
            get
            {
                var flow = Get<AppFlow>();
                return flow == null || flow.State == AppState.ModePlaying;
            }
        }

        static T Get<T>() where T : class => Services.Current.TryGet<T>(out var service) ? service : null;

        void ConnectInput()
        {
            var input = Get<IInteractionInput>();
            if (ReferenceEquals(input, _input)) return;
            if (_input != null) _input.Gesture -= OnGesture;
            _input = input;
            if (_input != null) _input.Gesture += OnGesture;
        }

        void ConnectBindings()
        {
            var bindings = Get<IBindingService>();
            if (ReferenceEquals(bindings, _bindings)) return;
            if (_bindings != null) _bindings.BindingEnded -= OnBindingEnded;
            _bindings = bindings;
            if (_bindings != null) _bindings.BindingEnded += OnBindingEnded;
        }

        Camera ViewCamera()
        {
            var provider = Get<ICameraProvider>();
            if (provider != null && provider.HasCamera && provider.CameraTransform != null)
            {
                var cam = provider.CameraTransform.GetComponent<Camera>();
                if (cam != null) return cam;
            }

            return Camera.main;
        }

        /// <summary>
        /// Where a screen point meets something a prop can stand on: the top of a real object's proxy, the desk's
        /// proxy or another prop, else a detected plane. Side faces do not count. The ignored prop is the one being
        /// dragged, so it does not land on itself.
        /// </summary>
        bool TrySurfaceAt(Vector2 screenPoint, PlacedProp ignore, out Vector3 point)
        {
            point = default;
            var cam = ViewCamera();
            if (cam != null)
            {
                var mask = PhysicsLayers.RealProxyMask | PhysicsLayers.VirtualMask;
                var n = Physics.RaycastNonAlloc(cam.ScreenPointToRay(screenPoint), _hits, RayLength, mask, QueryTriggerInteraction.Ignore);
                var nearest = -1;
                for (var i = 0; i < n; i++)
                {
                    var c = _hits[i].collider;
                    if (ignore != null && ignore.Owns(c)) continue;
                    var prop = c.GetComponentInParent<PlacedProp>();
                    if (prop != null && prop.Definition != null && prop.Definition.Dynamic) continue;
                    if (nearest < 0 || _hits[i].distance < _hits[nearest].distance) nearest = i;
                }

                if (nearest >= 0 && _hits[nearest].normal.y >= 0.6f)
                {
                    point = _hits[nearest].point;
                    return true;
                }
            }

            var planes = Get<IPlaneProvider>();
            if (planes == null || !planes.TryRaycast(screenPoint, out var hit)) return false;
            point = hit.Pose.position;
            return true;
        }

        float FacingCamera(Vector3 point)
        {
            var cam = ViewCamera();
            if (cam == null) return 0f;
            var toCamera = cam.transform.position - point;
            toCamera.y = 0f;
            return toCamera.sqrMagnitude < 1e-6f ? 0f : Quaternion.LookRotation(toCamera).eulerAngles.y;
        }

        void SetYaw(PlacedProp prop, float yaw)
        {
            prop.transform.rotation = Quaternion.Euler(0f, BuilderEdits.WrapYaw(yaw), 0f);
            WakeAndRebind(prop);
            Changed?.Invoke();
        }

        /// <summary>After an edit, a bound prop keeps its new pose relative to its object, and a resting body wakes up.</summary>
        void WakeAndRebind(PlacedProp prop)
        {
            if (prop.Body != null && !prop.Body.isKinematic) prop.Body.WakeUp();
            if (prop.IsBound) Bind(prop, prop.BoundEntityId);
        }

        bool StillOn(PlacedProp prop, int entityId)
        {
            var world = Get<IRealityWorld>();
            if (world == null || !world.TryGetObject(entityId, out var e)) return false;
            return BuilderEdits.FootprintDistance(e.Position, e.Rotation, e.Extents * 0.5f, prop.transform.position) <= BuilderEdits.BindReach;
        }

        static Vector3 Center(PlacedProp prop)
        {
            var height = prop.Definition != null ? prop.Definition.Size.y * prop.Scale : 0.05f;
            return prop.transform.position + prop.transform.up * (height * 0.5f);
        }

        void Remove(PlacedProp prop)
        {
            if (prop.IsBound) Unbind(prop);
            if (ReferenceEquals(_selected, prop)) _selected = null;
            if (ReferenceEquals(_drag, prop))
            {
                _drag = null;
                _dragBoundTo = -1;
            }

            _props.Remove(prop);
            Log.Info(LogCategory.Game, $"builder deleted {prop.name}");
            Destroy(prop.gameObject);
            Changed?.Invoke();
        }

        void Clear()
        {
            _scratch.Clear();
            _scratch.AddRange(_props);
            foreach (var prop in _scratch)
                if (prop != null) Remove(prop);
            _props.Clear();
            _selected = null;
            _armed = null;
            _drag = null;
            _dragBoundTo = -1;
        }

        /// <summary>Removes the oldest balls and crates until at most <paramref name="keep"/> are left.</summary>
        void TrimDynamic(int keep)
        {
            var count = 0;
            foreach (var p in _props)
                if (p.Definition.Dynamic) count++;
            for (var i = 0; i < _props.Count && count > keep; i++)
            {
                if (!_props[i].Definition.Dynamic) continue;
                Remove(_props[i]);
                i--;
                count--;
            }
        }

        void RemoveFallen()
        {
            var cam = ViewCamera();
            var floor = (cam != null ? cam.transform.position.y : 0f) - FallLimit;
            for (var i = _props.Count - 1; i >= 0; i--)
            {
                var p = _props[i];
                if (p == null) _props.RemoveAt(i);
                else if (p.transform.position.y < floor) Remove(p);
            }
        }

        void UpdateGizmos()
        {
            var world = Get<IRealityWorld>();
            foreach (var prop in _props)
            {
                if (prop.Gizmo == null) continue;
                if (!prop.IsBound || _bindings == null || world == null || !_bindings.TryGet(prop.transform, out var binding) ||
                    !world.TryGetObject(binding.EntityId, out var entity))
                {
                    if (prop.Gizmo.State != BindingGizmoState.Hidden) prop.Gizmo.Hide();
                    continue;
                }

                prop.Gizmo.Show(prop.transform.position, entity.Position, BindingGizmo.StateFor(binding, ReferenceEquals(prop, _selected)));
            }
        }

        void UpdateSelectionMarker()
        {
            if (_selected == null)
            {
                if (_selectionMarker != null && _selectionMarker.activeSelf) _selectionMarker.SetActive(false);
                return;
            }

            if (_selectionMarker == null) _selectionMarker = CreateSelectionMarker();
            if (!_selectionMarker.activeSelf) _selectionMarker.SetActive(true);
            var size = _selected.Definition.Size;
            var diameter = Mathf.Max(size.x, size.z) * _selected.Scale * 1.4f + 0.02f;
            _selectionMarker.transform.SetPositionAndRotation(_selected.transform.position + Vector3.up * 0.002f, Quaternion.identity);
            _selectionMarker.transform.localScale = new Vector3(diameter, 0.001f, diameter);
        }

        GameObject CreateSelectionMarker()
        {
            var marker = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            marker.name = "SelectionRing";
            marker.layer = 2; // Ignore Raycast, so it never blocks picking while its collider is being removed.
            Destroy(marker.GetComponent<Collider>());
            marker.transform.SetParent(transform, false);
            if (_selectionMaterial != null) marker.GetComponent<Renderer>().sharedMaterial = _selectionMaterial;
            return marker;
        }

        BindingGizmo CreateGizmo(Transform parent)
        {
            var go = new GameObject("BindingLine");
            go.transform.SetParent(parent, false);
            var line = go.AddComponent<LineRenderer>();
            if (_lineMaterial != null) line.sharedMaterial = _lineMaterial;
            return go.AddComponent<BindingGizmo>();
        }

        /// <summary>A plain cube for an entry without a prefab, so a broken catalog never stops the Builder.</summary>
        GameObject Fallback(PropDefinition definition, Vector3 position, Quaternion rotation)
        {
            var root = new GameObject();
            root.layer = PhysicsLayers.Virtual;
            root.transform.SetParent(transform, false);
            root.transform.SetPositionAndRotation(position, rotation);
            var cube = GameObject.CreatePrimitive(PrimitiveType.Cube);
            cube.layer = PhysicsLayers.Virtual;
            cube.transform.SetParent(root.transform, false);
            cube.transform.localScale = definition.Size;
            cube.transform.localPosition = Vector3.up * (definition.Size.y * 0.5f);
            var body = root.AddComponent<Rigidbody>();
            body.isKinematic = !definition.Dynamic;
            return root;
        }

        void SetHint(string hint)
        {
            _hint = hint ?? string.Empty;
            Changed?.Invoke();
        }

        string DefaultHint()
        {
            if (_armed != null) return $"Tap the {PlaySpace.Surface} or a real object to place the {_armed.DisplayName.ToLowerInvariant()}.";
            if (_selected == null) return $"Pick a prop on the left, then tap the {PlaySpace.Surface}.";
            var name = _selected.DisplayName;
            var label = BoundLabel(_selected);
            if (label != null) return $"{name} rides on the {label}. Move the {label} and it follows.";
            if (_selected.MissingBindingLabel != null)
                return $"{name} was on a {_selected.MissingBindingLabel} that is not tracked now, so it is unbound. Put it on one and tap Bind.";
            return $"{name} selected. Drag to move, pinch to resize, twist to turn.";
        }
    }
}
