namespace SampleApp.Services;

/// <summary>
/// One short clip. Public test assets, not a social backend: the author, sound and
/// counters are demo metadata. Duration is also checked at playback.
/// </summary>
internal sealed record FeedClip(string Title, string Caption, string Url, int Seconds,
    string Author = "@xenoui", string Sound = "Original sound", int Likes = 0,
    int Comments = 0, int Shares = 0, int Saves = 0, uint Tint = 0xFF1F1F2A);

/// <summary>A local demo comment shown in the feed's comment sheet.</summary>
internal sealed record FeedComment(string Author, string Text, string Age, int Likes);

internal static class FeedCatalog
{
    // Sources and permissive asset terms: https://samplelib.com/sample-videos.html,
    // https://samplelib.com/license.html and the Android developer sample assets.
    // Remote availability is not guaranteed. Google-hosted clips come first: their
    // CDN starts fastest on slow networks.
    internal static readonly FeedClip[] Clips =
    [
        new("Android, on screen", "How a UI comes to life on real devices #android #dev",
            "https://storage.googleapis.com/androiddevelopers/samples_assets/exoplayer-test-media-1/mp4/android-screens-10s.mp4", 10,
            "@xenoui", "Original sound - xenoui", 96_500, 2_418, 6_300, 14_020, 0xFF0F2A1E),
        new("Behind the screens", "Twenty-five seconds of device footage #tech #mobile",
            "https://storage.googleapis.com/androiddevelopers/samples_assets/exoplayer-test-media-1/mp4/android-screens-25s.mp4", 25,
            "@xenoui", "Original sound - xenoui", 73_640, 1_288, 2_920, 8_115, 0xFF0F2433),
        new("Golden hour walk", "Vertical light study at the end of the day #portrait #fyp",
            "https://samplelib.com/vertical/sample-vertical-15s.mp4", 15,
            "@lumen.studio", "Original sound - lumen.studio", 128_400, 1_932, 4_210, 9_870, 0xFF3B2A1A),
        new("Five-second escape", "A quick visual break between two meetings #short #discovery",
            "https://samplelib.com/mp4/sample-5s.mp4", 5,
            "@quickcuts", "Chill beats - lofi.club", 48_210, 612, 1_204, 2_330, 0xFF14303A),
        new("City in portrait", "Ten seconds, one frame, one city #vertical #travel",
            "https://samplelib.com/vertical/sample-vertical-10s.mp4", 10,
            "@nomad.frames", "Night drive - synth.wave", 312_090, 5_877, 12_400, 30_115, 0xFF241A3B),
        new("Take ten", "Loop it, then loop it again #loop #motion",
            "https://samplelib.com/mp4/sample-10s.mp4", 10,
            "@motionlab", "Original sound - motionlab", 22_870, 340, 512, 1_090, 0xFF1A2E22),
        new("Slow down", "Stay a little longer. Breathe. #calm #explore",
            "https://samplelib.com/mp4/sample-15s.mp4", 15,
            "@stillwater", "Rain on glass - ambient", 64_300, 905, 1_870, 7_410, 0xFF13233A),
        new("Twenty seconds tall", "The full vertical cut, no crop #portrait #cinema",
            "https://samplelib.com/vertical/sample-vertical-20s.mp4", 20,
            "@lumen.studio", "Original sound - lumen.studio", 210_700, 3_310, 8_940, 19_660, 0xFF3A1F2A),
        new("Five, vertical", "Blink and you miss it #quick #vertical",
            "https://samplelib.com/vertical/sample-vertical-5s.mp4", 5,
            "@quickcuts", "Tick tock - percussion", 15_980, 207, 330, 880, 0xFF2E2A14),
        new("Twenty, wide", "A wider frame for a longer story #story #film",
            "https://samplelib.com/mp4/sample-20s.mp4", 20,
            "@frame.by.frame", "Strings in D - orchestra", 41_120, 760, 1_510, 4_005, 0xFF1C2238),
        new("Half a minute", "The longest clip in the feed, still under a minute #long",
            "https://samplelib.com/mp4/sample-30s.mp4", 30,
            "@frame.by.frame", "Strings in D - orchestra", 30_500, 498, 990, 2_640, 0xFF2A1A33)
    ];

    internal static readonly FeedComment[] Comments =
    [
        new("maya.codes", "The scroll physics on this feel native 🔥", "2h", 1_204),
        new("devon_k", "Which framework is this? The transitions are so smooth", "3h", 873),
        new("lumen.studio", "Thanks for featuring this one 🙏", "5h", 512),
        new("nina.ux", "Double tap to like works perfectly", "6h", 330),
        new("raf_builds", "C# on a canvas? Count me in", "8h", 214),
        new("tom.makes", "Swiping never stops between two clips 👌", "12h", 97),
        new("sora", "Here before it blows up", "1d", 41)
    ];
}
