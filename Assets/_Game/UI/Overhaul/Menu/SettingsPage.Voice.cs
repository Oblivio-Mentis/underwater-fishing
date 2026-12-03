using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace Raid.UI
{
    public sealed partial class SettingsPage
    {
        const float VoiceRowHeight = 51;
        static readonly string[] PercentLabels = MakePercentLabels();
        readonly List<RectTransform> afterSound = new();
        readonly List<float> baseRowY = new();
        readonly List<Selectable> voiceControls = new();
        readonly List<PeerRow> peerRows = new();
        float baseContentHeight, nextRosterRefresh;
        UiSettingRowView peerTemplate;
        TMP_Text muteTemplate;
        UiSettingRowView chat, microphone, volume, binding, test;
        TMP_Text voiceHeading, deviceNote, crewHeading, emptyCrew, inputLevel, conflictNote;
        string rejectedBinding;
        Button bindButton, testButton;
        bool disabledChat, disabledMic, revokedOpenMic;
        int previousLevel = -2;
        string shownBinding, bindingLabel;
        RaidVoice Voice => app.Context.Session?.Voice;

        static string[] MakePercentLabels()
        {
            var labels = new string[101];
            for (int i = 0; i < labels.Length; ++i) labels[i] = Number(i);
            return labels;
        }

        sealed class PeerRow
        {
            public ulong id;
            public UiSettingRowView row;
            public Button mute;
            public TMP_Text muteLabel;
            public string name;
        }

        // Reuse the authored rows and their exact slider, chevrons, font and hit areas.
        // Capture templates before the main form attaches listeners to them.
        void BindVoice()
        {
            var content = scroll.content;
            float lastSoundY = ((RectTransform)rows[6].transform).anchoredPosition.y;
            foreach (RectTransform child in content)
                if (child.anchoredPosition.y < lastSoundY) afterSound.Add(child);

            voiceHeading = VoiceLabel(UiText.VoiceSection, 22);
            chat = VoiceRow(rows[3], UiText.ChatEnabled);
            microphone = VoiceRow(rows[3], UiText.MicMode);
            binding = VoiceRow(rows[3], UiText.TalkKey);
            conflictNote = VoiceLabel("", 22);
            conflictNote.richText = false;
            conflictNote.textWrappingMode = TextWrappingModes.Normal;
            conflictNote.gameObject.SetActive(false);
            bindButton = ActionButton(binding, () => {
                if (Voice == null || !open || pending || app.HasDialog) return;
                rejectedBinding = null;
                Voice.BeginRebind(path => {
                    if (!open || string.IsNullOrEmpty(path)) return;
                    rejectedBinding = null;
                    draft.voiceBinding = path;
                    Refresh();
                }, (path, action) => {
                    if (!open) return;
                    rejectedBinding = UiText.KeyConflict(path, action);
                    RefreshVoice();
                });
            });
            volume = VoiceRow(rows[6], UiText.VoiceVolume);
            volume.slider.minValue = 0;
            volume.slider.maxValue = 100;
            volume.slider.wholeNumbers = true;
            volume.slider.onValueChanged.AddListener(v => {
                if (!open || pending) return;
                draft.voiceVolume = v / 100f;
                app.Audio.Apply(draft);
                Refresh();
            });

            deviceNote = VoiceLabel(UiText.DeviceNote, 22);
            deviceNote.textWrappingMode = TextWrappingModes.Normal;
            deviceNote.enableAutoSizing = true;
            deviceNote.fontSizeMax = 22;
            deviceNote.fontSizeMin = 17;
            test = VoiceRow(rows[3], UiText.MicTest);
            testButton = ActionButton(test, () => {
                var voice = Voice;
                if (voice != null && open && !pending && !app.HasDialog)
                    voice.SetTest(!voice.Testing);
                RefreshVoice();
            });
            inputLevel = VoiceLabel("", 22);
            crewHeading = VoiceLabel(UiText.CrewVoices, 22);
            emptyCrew = VoiceLabel(UiText.NoPeers, 24);
            MakePeerTemplate();

            chat.previous.onClick.AddListener(() => ChangeVoicePermission(false, draft.micMode));
            chat.next.onClick.AddListener(() => ChangeVoicePermission(true, draft.micMode));
            microphone.previous.onClick.AddListener(() => ChangeVoicePermission(draft.voiceChat, draft.micMode - 1));
            microphone.next.onClick.AddListener(() => ChangeVoicePermission(draft.voiceChat, draft.micMode + 1));
            voiceControls.AddRange(new Selectable[] { chat.previous, chat.next, microphone.previous, microphone.next,
                bindButton, volume.slider, testButton });
            foreach (var control in voiceControls)
                if (control.targetGraphic is SettingsGlyph) control.gameObject.AddComponent<SettingsControlFeedback>();
        }

        void ChangeVoicePermission(bool enabled, int mode)
        {
            if (!open || pending || app.HasDialog) return;
            draft.voiceChat = enabled;
            draft.micMode = Mathf.Clamp(mode, 0, 2);
            disabledChat |= !enabled;
            disabledMic |= draft.micMode == 2;
            revokedOpenMic |= app.Settings.micMode == 1 && draft.micMode != 1;
            Voice?.PreviewPrivacy(enabled, draft.micMode);
            if (!enabled || draft.micMode == 2) Voice?.SetTest(false);
            Refresh();
        }

        void CloseVoice()
        {
            for (int i = peerRows.Count - 1; i >= 0; --i) RemovePeerRow(i);
            ApplyVoiceSpace(0);
            Voice?.FinishPeerGains(false);
            rejectedBinding = null;
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            reviewRoster = false;
#endif
            Voice?.SetTest(false);
            Voice?.CancelRebind();
            // Cancel must never silently resume a microphone or chat explicitly switched off.
            if (disabledChat || disabledMic || revokedOpenMic)
            {
                if (disabledChat) app.Settings.voiceChat = false;
                if (disabledMic) app.Settings.micMode = 2;
                else if (revokedOpenMic) app.Settings.micMode = 0;
                app.Settings.Save();
                Voice?.CommitPrivacy();
            }
            revokedOpenMic = disabledMic = disabledChat = false;
        }

        TMP_Text VoiceLabel(string caption, float size)
        {
            var label = Instantiate(rows[6].caption, scroll.content);
            label.name = caption;
            label.text = caption;
            label.fontSize = size;
            label.rectTransform.sizeDelta = new Vector2(817, 48);
            label.raycastTarget = false;
            return label;
        }

        UiSettingRowView VoiceRow(UiSettingRowView template, string title)
        {
            var row = Instantiate(template, scroll.content);
            row.name = title;
            row.caption.text = title;
            return row;
        }

        Button ActionButton(UiSettingRowView row, UnityEngine.Events.UnityAction click)
        {
            row.previous.gameObject.SetActive(false);
            row.next.gameObject.SetActive(false);
            var button = row.value.gameObject.AddComponent<Button>();
            row.value.raycastTarget = true;
            button.targetGraphic = row.value;
            button.colors = reset.colors;
            button.onClick.AddListener(click);
            return button;
        }

        void RefreshVoice()
        {
            var voice = Voice;
            bool available = voice != null && voice.Available;
            bool testing = voice != null && voice.Testing;
            UiKit.Set(chat.value, Switch(draft.voiceChat ? 1 : 0));
            chat.previous.interactable = !pending && draft.voiceChat;
            chat.next.interactable = !pending && !draft.voiceChat;
            UiKit.Set(microphone.value, UiText.MicModes[draft.micMode]);
            microphone.previous.interactable = !pending && draft.micMode > 0;
            microphone.next.interactable = !pending && draft.micMode < 2;
            bool rebinding = voice != null && voice.Rebinding;
            string conflict = rebinding ? rejectedBinding :
                voice?.BindingConflict != null && draft.voiceBinding == app.Settings.voiceBinding ?
                    UiText.KeyConflict(draft.voiceBinding, voice.BindingConflict) : null;
            bool showConflict = !string.IsNullOrEmpty(conflict);
            if (showConflict) UiKit.Set(conflictNote, conflict);
            if (conflictNote.gameObject.activeSelf != showConflict)
            {
                conflictNote.gameObject.SetActive(showConflict);
                LayoutVoice();
            }
            if (shownBinding != draft.voiceBinding)
            {
                shownBinding = draft.voiceBinding;
                bindingLabel = HudKeyLabel.FromPath(shownBinding);
            }
            UiKit.Set(binding.value, rebinding ? UiText.PressTalkKey : bindingLabel);
            bindButton.interactable = !pending && !rebinding && voice != null && draft.micMode == 0;
            volume.slider.interactable = !pending;
            int percent = Mathf.RoundToInt(draft.voiceVolume * 100);
            volume.slider.SetValueWithoutNotify(percent);
            UiKit.Set(volume.value, PercentLabels[percent]);
            UiKit.Set(test.value, testing ? UiText.StopMicTest : UiText.StartMicTest);
            testButton.interactable = !pending && voice != null && app.Settings.voiceChat && app.Settings.micMode != 2 &&
                draft.voiceChat && draft.micMode != 2 && !disabledChat && !disabledMic && !rebinding;
            UiKit.Set(deviceNote, voice != null && voice.CaptureError ? UiText.MicUnavailable : available ? UiText.DeviceNote : UiText.DeviceNote + " · " + UiText.VoiceOffline);
            int level = testing && available && !voice.CaptureError ?
                Mathf.RoundToInt(Mathf.Clamp01(voice.Level) * 100) : -1;
            if (level != previousLevel)
            {
                previousLevel = level;
                UiKit.Set(inputLevel, UiText.SignalLevel + "   " + (level >= 0 ? PercentLabels[level] : "—"));
            }
        }

        void RefreshVoiceRoster()
        {
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            if (reviewRoster) return;
#endif
            var voice = Voice;
            var peers = voice?.Peers;
            int count = peers?.Count ?? 0;
            bool inSession = app.Context.Session && app.Context.Session.SteamMode &&
                app.Context.Session.lobby && (app.Context.Session.lobby.AwaitingPlayer || app.Context.Session.Connected);
            bool changed = crewHeading.gameObject.activeSelf != inSession;
            crewHeading.gameObject.SetActive(inSession);
            emptyCrew.gameObject.SetActive(inSession && count == 0);
            for (int i = peerRows.Count - 1; i >= 0; --i)
            {
                var item = peerRows[i];
                bool present = false;
                for (int j = 0; inSession && j < count; ++j)
                    if (peers[j].Id == item.id) { present = true; break; }
                if (present) continue;
                if (EventSystem.current?.currentSelectedGameObject is GameObject selected &&
                    selected.transform.IsChildOf(item.row.transform)) Focus();
                RemovePeerRow(i);
                changed = true;
            }
            for (int i = 0; inSession && i < count; ++i)
            {
                var peer = peers[i];
                PeerRow item = null;
                foreach (var existing in peerRows)
                    if (existing.id == peer.Id) { item = existing; break; }
                if (item == null)
                {
                    item = MakePeerRow(peer.Id);
                    peerRows.Add(item);
                    changed = true;
                }
                if (item.name != peer.Name)
                {
                    item.name = peer.Name;
                    UiKit.Set(item.row.caption, (peer.Name ?? "").Replace('\r', ' ').Replace('\n', ' ').Replace('\t', ' '));
                }
                bool muted = voice.PeerMuted(peer.Id);
                UiKit.Set(item.muteLabel, muted ? UiText.PeerSilent : UiText.PeerSound);
                item.mute.interactable = !pending;
                item.row.slider.interactable = !pending;
                int percent = Mathf.RoundToInt(100 * voice.PeerGain(peer.Id));
                item.row.slider.SetValueWithoutNotify(percent);
                UiKit.Set(item.row.value, PercentLabels[percent]);
            }
            if (changed) LayoutVoice();
        }

        void RemovePeerRow(int i)
        {
            var item = peerRows[i];
            navigation.Remove(item.row.slider);
            navigation.Remove(item.mute);
            item.row.gameObject.SetActive(false);
            Destroy(item.row.gameObject);
            peerRows.RemoveAt(i);
        }

        void MakePeerTemplate()
        {
            // Both skins style this dormant template before a Steam peer joins.
            var row = peerTemplate = Instantiate(rows[6], transform);
            row.gameObject.SetActive(false);
            row.slider.minValue = 0;
            row.slider.maxValue = 100;
            row.slider.wholeNumbers = true;
            row.slider.gameObject.AddComponent<SettingsControlFeedback>();
            row.caption.richText = false;
            row.caption.parseCtrlCharacters = false;
            row.caption.overflowMode = TextOverflowModes.Ellipsis;
            row.caption.rectTransform.sizeDelta = new Vector2(223, 48);
            row.caption.fontSize = 25;
            var muteText = muteTemplate = Instantiate(row.caption, row.transform);
            muteText.name = "Mute peer";
            muteText.rectTransform.anchoredPosition = new Vector2(235, -24);
            muteText.rectTransform.sizeDelta = new Vector2(166, 48);
            muteText.fontSize = 24;
            muteText.alignment = TextAlignmentOptions.MidlineRight;
            muteText.raycastTarget = true;
            var mute = muteText.gameObject.AddComponent<Button>();
            mute.targetGraphic = muteText;
            mute.colors = reset.colors;
        }

        PeerRow MakePeerRow(ulong id)
        {
            var row = VoiceRow(peerTemplate, UiText.CrewVoices);
            var mute = row.transform.Find(muteTemplate.name).GetComponent<Button>();
            var muteText = (TMP_Text)mute.targetGraphic;
            row.gameObject.SetActive(true);
            mute.onClick.AddListener(() => {
                var voice = Voice;
                if (voice == null || !open || pending) return;
                voice.SetPeerMuted(id, !voice.PeerMuted(id));
                RefreshVoiceRoster();
            });
            row.slider.onValueChanged.AddListener(value => {
                if (!open || pending) return;
                Voice?.PreviewPeerGain(id, value / 100f);
                UiKit.Set(row.value, PercentLabels[Mathf.RoundToInt(value)]);
                apply.button.interactable = Dirty && !pending;
                RefreshNavigation();
            });
            int index = navigation.IndexOf(rows[7].slider);
            navigation.Insert(index, mute);
            navigation.Insert(index + 1, row.slider);
            return new PeerRow { id = id, row = row, mute = mute, muteLabel = muteText };
        }

        internal void StyleVoice(InGameSettingsLayout layout)
        {
            layout.Section(voiceHeading);
            layout.Section(crewHeading);
            layout.Section(tutorialHeading);
            layout.Row(tutorialEnabledRow);
            layout.Row(tutorialResetRow);
            foreach (var row in new[] { chat, microphone, binding, volume, test }) layout.Row(row);
            layout.Row(peerTemplate, captionSize: 21, mute: muteTemplate);
            layout.Note(deviceNote, 18);
            layout.Note(conflictNote, 18);
            layout.Note(inputLevel);
            layout.Note(emptyCrew);
        }

        void CaptureVoiceSpace()
        {
            baseRowY.Clear();
            foreach (var rect in afterSound) baseRowY.Add(rect.anchoredPosition.y);
            baseContentHeight = scroll.content.sizeDelta.y;
        }

        void ApplyVoiceSpace(float extra)
        {
            for (int i = 0; i < baseRowY.Count; i++)
            {
                var rect = afterSound[i];
                rect.anchoredPosition = new Vector2(rect.anchoredPosition.x, baseRowY[i] - extra);
            }
            scroll.content.sizeDelta = new Vector2(scroll.content.sizeDelta.x, baseContentHeight + extra);
        }

        void LayoutVoice()
        {
            float lastSoundY = ((RectTransform)rows[6].transform).anchoredPosition.y;
            float start = lastSoundY - (inPause ? 59 : 70);
            float y = start;
            void Place(Component element)
            {
                var rect = (RectTransform)element.transform;
                rect.anchoredPosition = new Vector2(rect.anchoredPosition.x, y);
                y -= inPause ? 47 : VoiceRowHeight;
            }
            Place(voiceHeading); Place(chat); Place(microphone); Place(binding);
            if (conflictNote.gameObject.activeSelf) Place(conflictNote);
            Place(volume);
            Place(deviceNote); Place(test); Place(inputLevel);
            if (crewHeading.gameObject.activeSelf)
            {
                Place(crewHeading);
                if (peerRows.Count == 0) Place(emptyCrew);
                foreach (var item in peerRows) Place(item.row);
            }
            Place(tutorialHeading);
            Place(tutorialEnabledRow);
            Place(tutorialResetRow);
            ApplyVoiceSpace(start - y + (inPause ? 10 : 19));
            RefreshNavigation();
        }

#if UNITY_EDITOR || DEVELOPMENT_BUILD
        bool reviewRoster;
        internal void BeginVoiceRebindForReview() => bindButton.onClick.Invoke();
        internal bool ShowsConflictForReview => conflictNote.gameObject.activeInHierarchy && rejectedBinding != null;

        // A display-only fixture for PauseReview in a local match. It never requests a microphone
        // or registers imaginary users with Steam, the voice transport or the preferences store.
        internal bool ShowVoiceReviewRows(int count)
        {
            if (!open || !app.Context.Connected || app.Context.Session.SteamMode || count < peerRows.Count || count > 3)
                return false;
            reviewRoster = true;
            crewHeading.gameObject.SetActive(true);
            emptyCrew.gameObject.SetActive(count == 0);
            string[] names = { "Исследователь с очень длинным именем", "Тест · Duplicate", "Тест · Duplicate" };
            while (peerRows.Count < count)
            {
                int index = peerRows.Count;
                var item = MakePeerRow((ulong)(index + 1));
                item.row.caption.text = names[index];
                item.muteLabel.text = index == 1 ? UiText.PeerSilent : UiText.PeerSound;
                int gain = index == 2 ? 60 : 100;
                item.row.slider.SetValueWithoutNotify(gain);
                item.row.value.text = Number(gain);
                peerRows.Add(item);
            }
            LayoutVoice();
            Canvas.ForceUpdateCanvases();
            scroll.StopMovement();
            var position = scroll.content.anchoredPosition;
            position.y = -voiceHeading.rectTransform.anchoredPosition.y - 36;
            scroll.content.anchoredPosition = position;
            return peerRows.Count == count;
        }

        internal bool ReviewVoiceControls()
        {
            if (!ReviewVoiceGeometry())
            {
                Debug.LogWarning("Voice settings review: row bounds overlap or exceed scroll content.");
                return false;
            }
            if (!PointerReaches(bindButton) ||
                !PointerReaches(volume.slider)) return false;
            foreach (var item in peerRows)
                if (!PointerReaches(item.mute) || !PointerReaches(item.row.slider)) return false;
            return true;
        }

        static bool PointerReaches(Selectable control)
        {
            var rect = (RectTransform)control.transform;
            var point = RectTransformUtility.WorldToScreenPoint(null, rect.TransformPoint(rect.rect.center));
            var pointer = new PointerEventData(EventSystem.current) { position = point };
            var hits = new List<RaycastResult>();
            EventSystem.current.RaycastAll(pointer, hits);
            if (hits.Count > 0 && hits[0].gameObject.GetComponentInParent<Selectable>() == control) return true;
            string hit = hits.Count == 0 ? "(none)" : hits[0].gameObject.name;
            Debug.LogWarning("Voice settings review: " + control.transform.parent.name + "/" + control.name +
                " at " + point + " hit " + hit + " instead.");
            return false;
        }

        internal bool ReviewVoiceGeometry()
        {
            var content = scroll.content;
            Rect Bounds(RectTransform rect)
            {
                var lo = content.InverseTransformPoint(rect.TransformPoint(rect.rect.min));
                var hi = content.InverseTransformPoint(rect.TransformPoint(rect.rect.max));
                return Rect.MinMaxRect(lo.x,lo.y,hi.x,hi.y);
            }
            var ordered = new List<Component> { rows[6], voiceHeading, chat, microphone, binding };
            if (conflictNote.gameObject.activeSelf) ordered.Add(conflictNote);
            ordered.AddRange(new Component[] { volume, deviceNote, test, inputLevel });
            if (crewHeading.gameObject.activeSelf)
            {
                ordered.Add(crewHeading);
                if (peerRows.Count == 0) ordered.Add(emptyCrew);
                foreach (var item in peerRows)
                {
                    ordered.Add(item.row);
                    if (Bounds(item.row.caption.rectTransform).xMax > Bounds(item.muteLabel.rectTransform).xMin ||
                        Bounds(item.muteLabel.rectTransform).xMax > Bounds((RectTransform)item.row.slider.transform).xMin) return false;
                }
            }
            ordered.Add(content.Find(UiText.CameraGroup));
            ordered.Add(reset);
            float previousBottom = content.rect.yMax;
            foreach (var element in ordered)
            {
                var bounds = Bounds((RectTransform)element.transform);
                if (bounds.yMax > previousBottom + .5f || bounds.yMin < content.rect.yMin - .5f ||
                    bounds.xMin < -.5f || bounds.xMax > content.rect.width + .5f) return false;
                previousBottom = bounds.yMin;
            }
            var outline = chat.transform.Find("Row outline");
            return Mathf.Approximately(content.rect.width, inPause ? 720 : 841) &&
                (!outline || outline.gameObject.activeSelf == inPause);
        }
#endif
    }
}
