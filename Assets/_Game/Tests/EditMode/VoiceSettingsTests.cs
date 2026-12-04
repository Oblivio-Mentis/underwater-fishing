using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.Reflection;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.InputSystem;

namespace Raid.Tests
{
    public sealed class VoiceSettingsTests
    {
        // The shipping menu and Steam integration live in the predefined gameplay assembly.
        static readonly Type Settings = Type.GetType("Raid.UI.UiSettings, Assembly-CSharp", true);
        static readonly Type Peers = Type.GetType("Raid.VoicePreferences, Assembly-CSharp", true);
        static readonly Type Peer = Type.GetType("Raid.VoicePeer, Assembly-CSharp", true);
        const BindingFlags Methods = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static;
        static readonly MethodInfo Load = Peers.GetMethod("Load", Methods, null, new[] { typeof(string) }, null);
        static readonly MethodInfo Save = Peers.GetMethod("Save", Methods, null,
            new[] { typeof(string), typeof(float), typeof(bool), typeof(string) }, null);

        [Test]
        public void NewProfileDefaultsToPushToTalk()
        {
            object settings = Activator.CreateInstance(Settings);
            Assert.That(Settings.GetField("voiceChat").GetValue(settings), Is.True);
            Assert.That(Settings.GetField("micMode").GetValue(settings), Is.EqualTo(0));
            Assert.That(Settings.GetField("voiceVolume").GetValue(settings), Is.EqualTo(1f));
            Assert.That(Settings.GetField("voiceBinding").GetValue(settings), Is.EqualTo("<Keyboard>/m"));
        }

        [TestCase("voiceChat", false)]
        [TestCase("micMode", 1)]
        [TestCase("voiceVolume", .6f)]
        [TestCase("voiceBinding", "<Keyboard>/n")]
        public void EditingEachVoiceFieldChangesOnlyTheDraft(string fieldName, object value)
        {
            object saved = Activator.CreateInstance(Settings);
            object draft = Settings.GetMethod("Copy").Invoke(saved, null);
            var field = Settings.GetField(fieldName);
            var same = Settings.GetMethod("Same");
            object original = field.GetValue(saved);
            Assert.That(same.Invoke(saved, new[] { draft }), Is.True);
            field.SetValue(draft, value);
            Assert.That(field.GetValue(saved), Is.EqualTo(original));
            Assert.That(same.Invoke(saved, new[] { draft }), Is.False);
            field.SetValue(draft, original);
            Assert.That(same.Invoke(saved, new[] { draft }), Is.True);
        }

        [TestCase(null, "<Keyboard>/m")]
        [TestCase("<Keyboard>/n", "<Keyboard>/n")]
        [TestCase("<Mouse>/leftButton", "<Keyboard>/m")]
        [TestCase("<Keyboard>/Escape", "<Keyboard>/m")]
        [TestCase("<Keyboard>/notAKey", "<Keyboard>/m")]
        public void ValidateBindingPreservesRealKeysAndRejectsMenuInput(string path, string expected)
        {
            Assert.That(Settings.GetMethod("ValidateVoiceBinding").Invoke(null, new object[] { path }), Is.EqualTo(expected));
        }

        [Test]
        public void ShippedKeyboardActionAssetAndCodeDrivenCommandsStayReservedInLobby()
        {
            var validate = Settings.GetMethod("ValidateVoiceBinding");
            void Reserved(string path) => Assert.That(validate.Invoke(null, new object[] {path}), Is.EqualTo("<Keyboard>/m"), path);
            var asset = AssetDatabase.LoadAssetAtPath<InputActionAsset>("Assets/InputSystem_Actions.inputactions");
            Assert.That(asset, Is.Not.Null);
            foreach (var map in asset.actionMaps)
                foreach (var part in map.bindings)
                    if (part.path.StartsWith("<Keyboard>/", StringComparison.OrdinalIgnoreCase)) Reserved(part.path);
            foreach (var key in "v b q r f x l g h j k t y u i o f9 0 1 2 3 4 5 6 7 8 9 home end pageUp pageDown".Split(' '))
                Reserved("<Keyboard>/" + key);
        }

        [Test]
        public void RuntimeBindingOverrideReservesItsActualKeyAndExcludesTheVoiceAction()
        {
            var type = Type.GetType("Raid.UI.VoiceBindingRules, Assembly-CSharp", true);
            var find = type.GetMethod("LiveAction", Methods);
            var previous = Keyboard.current;
            var keyboard = InputSystem.AddDevice<Keyboard>();
            using var tool = new InputAction("VoiceTestAction", InputActionType.Button, "<Keyboard>/p");
            try
            {
                tool.ApplyBindingOverride("<Keyboard>/n");
                tool.Enable();
                var scratch = new List<InputAction>();
                string FindConflict(InputAction own) => (string)find.Invoke(null, new object[] {"<Keyboard>/n",own,scratch});
                Assert.That(FindConflict(null), Is.EqualTo("VoiceTestAction"));
                Assert.That(FindConflict(tool), Is.Null);
                tool.Disable();
                Assert.That(FindConflict(null), Is.Null);
            }
            finally
            {
                InputSystem.RemoveDevice(keyboard);
                if (previous != null && previous.added) previous.MakeCurrent();
            }
        }

        [Test]
        public void HudLabelUsesPhysicalKeyAndFollowsItsBindingOverride()
        {
            var label = Type.GetType("Raid.UI.HudKeyLabel, Assembly-CSharp", true).GetMethod("For", Methods);
            using var action = new InputAction("Board", InputActionType.Button, "<Keyboard>/e");
            string Read() => (string)label.Invoke(null, new object[] { action, "" });
            Assert.That(Read(), Is.EqualTo("E"));
            action.ApplyBindingOverride("<Keyboard>/n");
            Assert.That(Read(), Is.EqualTo("N"));
            action.ApplyBindingOverride("<Mouse>/leftButton");
            Assert.That(Read(), Is.EqualTo("ЛКМ"));
        }

        [Test]
        public void MissingMicrophoneTakesPrecedenceOverTestingOrRecordingIndicators()
        {
            var status = Type.GetType("Raid.UI.UiText, Assembly-CSharp",true).GetMethod("MicStatus");
            string Format(bool muted,bool online,bool error,bool test,bool rec) =>
                (string)status.Invoke(null,new object[] {muted,online,error,test,rec});
            Assert.That(Format(false,true,true,true,true), Is.EqualTo("МИКР. НЕДОСТУПЕН"));
            Assert.That(Format(false,false,false,false,false), Is.EqualTo("ГОЛОС НЕДОСТУПЕН"));
            Assert.That(Format(true,true,true,false,false), Is.Empty);
        }

        [Test]
        public void RebindingRejectsVAndItsSyntheticAnyKeyThenAcceptsPhysicalN()
        {
            var rules = Type.GetType("Raid.UI.VoiceBindingRules, Assembly-CSharp",true);
            var previous = Keyboard.current;
            var keyboard = InputSystem.AddDevice<Keyboard>();
            using var talk = new InputAction("VoiceTestPTT",InputActionType.Button,"<Keyboard>/m");
            string chosen = null, rejected = null;
            try
            {
                Func<string,string> conflict = path => path == "<Keyboard>/v" ? "scan" : null;
                Action<string> applied = path => chosen = path;
                Action<string,string> report = (path,action) => rejected = path;
                using var op = (InputActionRebindingExtensions.RebindingOperation)rules.GetMethod("CreateRebind",Methods)
                    .Invoke(null,new object[] {talk,conflict,applied,report});
                op.Start();
                void Keys(params Key[] keys)
                {
                    InputSystem.QueueStateEvent(keyboard,new UnityEngine.InputSystem.LowLevel.KeyboardState(keys));
                    InputSystem.Update();
                }
                Keys(Key.V);
                Keys();
                Assert.That(rejected, Is.EqualTo("<Keyboard>/v"));
                Assert.That(chosen, Is.Null);
                Assert.That(op.started, Is.True);
                Keys(Key.N);
                Assert.That(chosen, Is.EqualTo("<Keyboard>/n"));
                Assert.That(op.completed, Is.True);
            }
            finally
            {
                InputSystem.RemoveDevice(keyboard);
                if (previous != null && previous.added) previous.MakeCurrent();
            }
        }

        [TestCase("Prepared", false, false, false, false, 1)]
        [TestCase("WaitingForHost", false, false, false, false, 1)]
        [TestCase("Starting", false, false, false, false, 0)]
        [TestCase("InGame", true, true, true, true, 0)]
        [TestCase("InGame", false, true, false, true, 0)]
        [TestCase("InGame", false, true, true, false, 0)]
        [TestCase("InGame", false, false, true, true, 0)]
        [TestCase("InGame", false, true, true, true, 2)]
        public void SteamPhaseGatesPttBeforeTheMicrophoneOrTransport(string phase,bool loading,bool connected,bool avatar,bool world,int expected)
        {
            var service = Type.GetType("Raid.RaidVoice, Assembly-CSharp",true);
            var method = service.GetMethod("SelectPhase",Methods);
            object lobbyPhase = Enum.Parse(Type.GetType("Raid.SteamLobby+Phase, Assembly-CSharp",true),phase);
            byte result = (byte)method.Invoke(null,new object[] {true,loading,lobbyPhase,connected,avatar,world});
            Assert.That((int)result, Is.EqualTo(expected));
            Assert.That((byte)method.Invoke(null,new object[] {false,loading,lobbyPhase,connected,avatar,world}), Is.Zero);
        }

        [TestCase(true)]
        [TestCase(false)]
        public void SliderDraftFollowsApplyOrCancelWhileMutePersistsImmediately(bool commit)
        {
            string key = "RAID.test.voice." + Guid.NewGuid().ToString("N");
            try
            {
                object Read() => Load.Invoke(null,new object[] {key});
                var store = Read();
                Set(store,"101",.8f,false,key);
                Set(store,"102",.2f,false,key);
                var preview = Peers.GetMethod("PreviewGain");
                preview.Invoke(store,new object[] {"101",.45f});
                Assert.That(Peers.GetMethod("Gain").Invoke(store,new object[] {"101"}), Is.EqualTo(.45f));
                CheckEntry(Read(),"101",.8f,false);
                Peers.GetMethod("SaveMute").Invoke(store,new object[] {"101",true});
                CheckEntry(Read(),"101",.8f,true);
                Assert.That(Peers.GetProperty("HasPreview").GetValue(store), Is.True);
                Peers.GetMethod("FinishPreview").Invoke(store,new object[] {commit});
                float expected = commit ? .45f : .8f;
                Assert.That(Peers.GetMethod("Gain").Invoke(store,new object[] {"101"}), Is.EqualTo(expected));
                Assert.That(Peers.GetProperty("HasPreview").GetValue(store), Is.False);
                CheckEntry(Read(),"101",expected,true);
                CheckEntry(Read(),"102",.2f,false);
            }
            finally { PlayerPrefs.DeleteKey(key); }
        }

        static string IdWithDisplayName(ulong id, string name)
        {
            object peer = Activator.CreateInstance(Peer);
            Peer.GetProperty("Id").SetValue(peer, id);
            Peer.GetProperty("Name").SetValue(peer, name);
            return ((ulong)Peer.GetProperty("Id").GetValue(peer)).ToString(CultureInfo.InvariantCulture);
        }

        static object Find(object store, string id) => Peers.GetMethod("Find").Invoke(store, new object[] { id });
        static void Set(object store, string id, float gain, bool muted, string key) =>
            Save.Invoke(store, new object[] { id, gain, muted, key });
        static void CheckEntry(object store, string id, float gain, bool muted)
        {
            var entry = Find(store, id);
            Assert.That(entry, Is.Not.Null);
            Assert.That(entry.GetType().GetField("gain").GetValue(entry), Is.EqualTo(gain).Within(.0001f));
            Assert.That(entry.GetType().GetField("muted").GetValue(entry), Is.EqualTo(muted));
        }

        [Test]
        public void SameNamePeersKeepSeparateVolumeAndMuteAcrossReload()
        {
            string key = "RAID.test.voice." + Guid.NewGuid().ToString("N");
            try
            {
                string first = IdWithDisplayName(101, "Same diver"), second = IdWithDisplayName(102, "Same diver");
                var store = Load.Invoke(null, new object[] { key });
                Set(store, first, .7f, false, key);
                Set(store, second, .2f, true, key);
                Set(store, first, .7f, true, key);
                Set(store, first, .4f, true, key);
                store = Load.Invoke(null, new object[] { key });
                CheckEntry(store, first, .4f, true);
                CheckEntry(store, second, .2f, true);
                Set(store, first, .4f, false, key);
                store = Load.Invoke(null, new object[] { key });
                CheckEntry(store, first, .4f, false);
                CheckEntry(store, second, .2f, true);
                Assert.That(PlayerPrefs.GetString(key), Does.Not.Contain("Same diver"));
            }
            finally { PlayerPrefs.DeleteKey(key); }
        }

        [Test]
        public void PeerHistoryIsBoundedAndDropsDefaults()
        {
            string key = "RAID.test.voice." + Guid.NewGuid().ToString("N");
            try
            {
                var store = Load.Invoke(null, new object[] { key });
                for (int id = 1; id <= 65; ++id)
                    Set(store, id.ToString(CultureInfo.InvariantCulture), .5f, false, key);
                store = Load.Invoke(null, new object[] { key });
                Assert.That(((IList)Peers.GetField("entries").GetValue(store)).Count, Is.EqualTo(64));
                Assert.That(Find(store, "1"), Is.Null);
                CheckEntry(store, "65", .5f, false);
                Set(store, "65", 1f, false, key);
                Assert.That(Find(Load.Invoke(null, new object[] { key }), "65"), Is.Null);
            }
            finally { PlayerPrefs.DeleteKey(key); }
        }
    }
}
