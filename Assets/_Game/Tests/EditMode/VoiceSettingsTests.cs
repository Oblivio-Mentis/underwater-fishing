using System;
using System.Collections;
using System.Globalization;
using System.Reflection;
using NUnit.Framework;
using UnityEngine;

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
