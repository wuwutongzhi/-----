using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;
using WWAudio;

namespace WWAudio.Tests.Editor
{
    public sealed class WWAudioTests
    {
        private AudioDatabase _db;
        private AudioClip _clip;
        private AudioService _service;

        [SetUp]
        public void SetUp()
        {
            _db = ScriptableObject.CreateInstance<AudioDatabase>();
            _clip = AudioClip.Create("test_beep", 256, 1, 8000, false);
        }

        [TearDown]
        public void TearDown()
        {
            _service?.Dispose();
            _service = null;
            if (_clip != null) Object.DestroyImmediate(_clip);
            if (_db != null) Object.DestroyImmediate(_db);
        }

        [Test]
        public void Database_Lookup_CacheInvalidation_And_CollectCueIds()
        {
            _db.Cues.Add(new AudioCue { Id = "ui.click", Track = AudioTrack.Ui, Clips = new[] { _clip } });
            _db.Cues.Add(new AudioCue { Id = "voice.hello", Track = AudioTrack.Voice, Clips = new[] { _clip } });
            _db.InvalidateCache();

            Assert.IsTrue(_db.HasCue("ui.click"));
            Assert.IsTrue(_db.TryGetCue(" ui.click ", out var cue));
            Assert.AreEqual(AudioTrack.Ui, cue.Track);
            Assert.IsFalse(_db.HasCue("missing"));

            var allIds = _db.GetAllCueIds();
            Assert.AreEqual(2, allIds.Count);
            Assert.AreEqual("ui.click", allIds[0]);
            Assert.AreEqual("voice.hello", allIds[1]);

            var voiceIds = _db.GetAllCueIds(AudioTrack.Voice);
            Assert.AreEqual(1, voiceIds.Count);
            Assert.AreEqual("voice.hello", voiceIds[0]);
        }

        [Test]
        public void Database_Validate_DetectsEmptyDuplicateAndMissingClips()
        {
            _db.Cues.Add(new AudioCue { Id = "", Track = AudioTrack.Sfx, Clips = new[] { _clip } });
            _db.Cues.Add(new AudioCue { Id = "dup", Track = AudioTrack.Sfx, Clips = new[] { _clip } });
            _db.Cues.Add(new AudioCue { Id = "dup", Track = AudioTrack.Sfx, Clips = new AudioClip[0] });

            var issues = _db.Validate();
            Assert.IsTrue(issues.Exists(i => i.Severity == AudioValidationSeverity.Error && i.Message.Contains("为空")));
            Assert.IsTrue(issues.Exists(i => i.Severity == AudioValidationSeverity.Error && i.CueId == "dup"));
            Assert.IsTrue(issues.Exists(i => i.Severity == AudioValidationSeverity.Warning && i.CueId == "dup"));
        }

        [Test]
        public void Service_TrackVolumeMute_And_SettingsSnapshotRoundTrip()
        {
            _service = new AudioService(_db);
            var changed = new List<AudioTrack>();
            _service.TrackSettingsChanged += t => changed.Add(t);

            _service.SetTrackVolume(AudioTrack.Voice, 0.35f);
            _service.SetTrackMuted(AudioTrack.Bgm, true);

            Assert.AreEqual(0.35f, _service.GetTrackVolume(AudioTrack.Voice), 0.001f);
            Assert.IsTrue(_service.IsTrackMuted(AudioTrack.Bgm));
            CollectionAssert.Contains(changed, AudioTrack.Voice);
            CollectionAssert.Contains(changed, AudioTrack.Bgm);

            var snapshot = _service.CaptureSettings();

            _service.SetTrackVolume(AudioTrack.Voice, 1f);
            _service.SetTrackMuted(AudioTrack.Bgm, false);
            _service.RestoreSettings(snapshot);

            Assert.AreEqual(0.35f, _service.GetTrackVolume(AudioTrack.Voice), 0.001f);
            Assert.IsTrue(_service.IsTrackMuted(AudioTrack.Bgm));
        }

        [Test]
        public void Service_PlayClip_PlayVoiceClip_And_HasCue()
        {
            _db.Cues.Add(new AudioCue { Id = "sfx.ok", Track = AudioTrack.Sfx, Clips = new[] { _clip } });
            _db.InvalidateCache();
            _service = new AudioService(_db);

            Assert.IsTrue(_service.HasCue("sfx.ok"));
            Assert.IsFalse(_service.HasCue("sfx.none"));

            Assert.IsFalse(_service.PlayClip(null));
            Assert.IsFalse(_service.PlayVoiceClip(null));
            Assert.IsTrue(_service.PlayClip(_clip, AudioTrack.Sfx, 0.8f, 1.1f));
            Assert.IsTrue(_service.PlayVoiceClip(_clip, 0.9f));
            _service.StopVoice();

            _service.Dispose();
            Assert.IsFalse(_service.HasCue("sfx.ok"));
            Assert.IsFalse(_service.PlayClip(_clip));
            Assert.IsFalse(_service.PlayVoiceClip(_clip));
        }
    }
}
