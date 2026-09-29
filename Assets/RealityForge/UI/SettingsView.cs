using System;
using System.IO;
using RealityForge.Core;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.UI;

namespace RealityForge.UI
{
    /// <summary>Settings modal. Every change is validated and saved immediately by SettingsService.</summary>
    public sealed class SettingsView : FlowView
    {
        [SerializeField] GameObject _panel;
        [SerializeField] Button _close;
        [SerializeField] Button _preset;
        [SerializeField] Text _presetLabel;
        [SerializeField] Button _aiVision;
        [SerializeField] Text _aiVisionLabel;
        [SerializeField] Button _model;
        [SerializeField] Text _modelLabel;
        [SerializeField] Toggle _handTracking;
        [SerializeField] Toggle _reduceMotion;
        [SerializeField] Toggle _highContrast;
        [SerializeField] Toggle _haptics;
        [SerializeField] Toggle _debugOverlay;
        [SerializeField] Button _exportLog;
        [SerializeField] Text _exportStatus;
        [SerializeField] Slider _masterVolume;
        [SerializeField] Slider _textScale;
        [SerializeField] Button _reset;

        UnityAction _onClose, _onPreset, _onAiVision, _onModel, _onReset, _onExport;
        UnityAction<bool> _onHand, _onMotion, _onContrast, _onHaptics, _onDebug;
        UnityAction<float> _onVolume, _onTextScale;
        bool _refreshing;

        protected override void Bind()
        {
            _onClose = () => Flow.CloseModal();
            _onPreset = () => Change(s => s.performancePreset = Next(s.performancePreset));
            _onAiVision = () => Change(s => s.aiVisionMode = Next(s.aiVisionMode));
            _onModel = () => Change(s => s.detectorModel = Next(s.detectorModel));
            _onReset = () => Settings?.ResetToDefaults();
            _onHand = v => Change(s => s.handTrackingEnabled = v);
            _onMotion = v => Change(s => s.reduceMotion = v);
            _onContrast = v => Change(s => s.highContrast = v);
            _onHaptics = v => Change(s => s.hapticsEnabled = v);
            _onDebug = v => Change(s => s.debugOverlayEnabled = v);
            _onExport = ExportLog;
            _onVolume = v => Change(s => s.masterVolume = v);
            _onTextScale = v => Change(s => s.textScale = v);

            _close.onClick.AddListener(_onClose);
            _preset.onClick.AddListener(_onPreset);
            _aiVision.onClick.AddListener(_onAiVision);
            _model.onClick.AddListener(_onModel);
            _reset.onClick.AddListener(_onReset);
            _handTracking.onValueChanged.AddListener(_onHand);
            _reduceMotion.onValueChanged.AddListener(_onMotion);
            _highContrast.onValueChanged.AddListener(_onContrast);
            _haptics.onValueChanged.AddListener(_onHaptics);
            _debugOverlay.onValueChanged.AddListener(_onDebug);
            _exportLog.onClick.AddListener(_onExport);
            _masterVolume.onValueChanged.AddListener(_onVolume);
            _textScale.onValueChanged.AddListener(_onTextScale);
            _textScale.minValue = AppSettings.MinTextScale;
            _textScale.maxValue = AppSettings.MaxTextScale;

            if (Settings != null) Settings.Changed += OnSettingsChanged;
        }

        protected override void Unbind()
        {
            _close.onClick.RemoveListener(_onClose);
            _preset.onClick.RemoveListener(_onPreset);
            _aiVision.onClick.RemoveListener(_onAiVision);
            _model.onClick.RemoveListener(_onModel);
            _reset.onClick.RemoveListener(_onReset);
            _handTracking.onValueChanged.RemoveListener(_onHand);
            _reduceMotion.onValueChanged.RemoveListener(_onMotion);
            _highContrast.onValueChanged.RemoveListener(_onContrast);
            _haptics.onValueChanged.RemoveListener(_onHaptics);
            _debugOverlay.onValueChanged.RemoveListener(_onDebug);
            _exportLog.onClick.RemoveListener(_onExport);
            _masterVolume.onValueChanged.RemoveListener(_onVolume);
            _textScale.onValueChanged.RemoveListener(_onTextScale);
            if (Settings != null) Settings.Changed -= OnSettingsChanged;
        }

        protected override void Refresh()
        {
            _panel.SetActive(Flow.Modal == Modal.Settings);
            if (Settings == null) return;

            var s = Settings.Current;
            _refreshing = true;
            _presetLabel.text = "Performance: " + Label(s.performancePreset);
            _aiVisionLabel.text = "AI Vision: " + Label(s.aiVisionMode);
            _modelLabel.text = "Detector model: " + s.detectorModel;
            var handSupported = Services.Current.TryGet(out IInteractionStatus input) && input.HandTrackingSupported;
            _handTracking.isOn = s.handTrackingEnabled && handSupported;
            _handTracking.interactable = handSupported;
            _reduceMotion.isOn = s.reduceMotion;
            _highContrast.isOn = s.highContrast;
            _haptics.isOn = s.hapticsEnabled;
            _debugOverlay.isOn = s.debugOverlayEnabled;
            _masterVolume.value = s.masterVolume;
            _textScale.value = s.textScale;
            _refreshing = false;
        }

        protected override void OnUnavailable() => _panel.SetActive(false);

        void OnSettingsChanged(AppSettings _) => Refresh();

        void ExportLog()
        {
            try
            {
                var dir = Path.Combine(Application.persistentDataPath, "logs");
                var build = BuildMetadata.Current;
                var path = LogExporter.Export(Log.Ring, dir, build, LogExporter.DeviceInfo());
                Log.Info(LogCategory.UI, "log exported to " + path);
                var shared = AndroidShare.IsSupported && AndroidShare.ShareText("RealityForge log " + build.ShortHash, File.ReadAllText(path));
                _exportStatus.text = "Saved " + Path.GetFileName(path) + (shared ? string.Empty : " (in the app logs folder)");
            }
            catch (Exception e)
            {
                Log.Error(LogCategory.UI, "log export failed: " + e.Message);
                _exportStatus.text = "Export failed: " + e.Message;
            }
        }

        void Change(Action<AppSettings> change)
        {
            if (_refreshing || Settings == null) return;
            Settings.Update(change);
        }

        static T Next<T>(T value) where T : struct, Enum
        {
            var all = (T[])Enum.GetValues(typeof(T));
            var index = Array.IndexOf(all, value);
            return all[(index + 1) % all.Length];
        }

        static string Label(PerformancePreset p) =>
            p == PerformancePreset.BatterySaver ? "Battery Saver" : p.ToString();

        static string Label(AiVisionMode m)
        {
            switch (m)
            {
                case AiVisionMode.LabelsAndIds: return "Labels + IDs";
                default: return m.ToString();
            }
        }
    }
}
