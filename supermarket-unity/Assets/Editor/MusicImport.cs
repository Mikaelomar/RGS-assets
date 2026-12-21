// Import settings for the store music in Resources/Music/ (made by Tools/Audio/make_store_music.py): the pieces
// stream from the game's data as Vorbis instead of being unpacked into memory (a few MB each would be tens of MB
// of samples), and keep their stereo and sample rate.
using UnityEditor;
using UnityEngine;

namespace Supermarket.EditorTools
{
    public class MusicImport : AssetPostprocessor
    {
        const string Folder = "/Resources/Music/";

        // bump to reimport the music after changing these settings
        public override uint GetVersion() => 1;

        void OnPreprocessAudio()
        {
            if (!assetPath.Contains(Folder)) return;
            var ai = (AudioImporter)assetImporter;
            ai.forceToMono = false;
            ai.loadInBackground = true;
            var s = ai.defaultSampleSettings;
            s.loadType = AudioClipLoadType.Streaming;
            s.compressionFormat = AudioCompressionFormat.Vorbis;
            s.quality = 0.6f;
            s.sampleRateSetting = AudioSampleRateSetting.PreserveSampleRate;
            ai.defaultSampleSettings = s;
        }
    }
}
