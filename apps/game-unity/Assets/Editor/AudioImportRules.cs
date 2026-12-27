// Import rules for game sounds (README step 9): mono, 22.05 kHz, Vorbis. Short effects are
// decompressed on load (no CPU cost when played); the music loop streams from disk.
using UnityEditor;
using UnityEngine;

namespace DotBoard.EditorTools
{
    public sealed class AudioImportRules : AssetPostprocessor
    {
        void OnPreprocessAudio()
        {
            if (!assetPath.StartsWith("Assets/Resources/Audio/")) return;
            var imp = (AudioImporter)assetImporter;
            bool music = assetPath.Contains("music");
            imp.forceToMono = true;
            imp.loadInBackground = music;
            var s = imp.defaultSampleSettings;
            s.loadType = music ? AudioClipLoadType.Streaming : AudioClipLoadType.DecompressOnLoad;
            s.compressionFormat = AudioCompressionFormat.Vorbis;
            s.quality = music ? 0.5f : 0.7f;
            s.sampleRateSetting = AudioSampleRateSetting.OverrideSampleRate;
            s.sampleRateOverride = 22050;
            s.preloadAudioData = !music;
            imp.defaultSampleSettings = s;
        }
    }
}
