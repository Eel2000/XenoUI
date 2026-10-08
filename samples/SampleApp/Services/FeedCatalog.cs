namespace SampleApp.Services;

/// <summary>Public test assets, not a social backend. Duration is also checked at playback.</summary>
internal sealed record FeedClip(string Title, string Caption, string Url, int Seconds);

internal static class FeedCatalog
{
    // Source and permissive asset terms: https://samplelib.com/sample-videos.html
    // https://samplelib.com/license.html . Remote availability is not guaranteed.
    internal static readonly FeedClip[] Clips =
    [
        new("Portrait session", "A vertical format study. #portrait #shorts", "https://samplelib.com/vertical/sample-vertical-15s.mp4", 15),
        new("Five-second escape", "A quick visual break. #short #discovery", "https://samplelib.com/mp4/sample-5s.mp4", 5),
        new("Take ten", "Ten seconds, one moment. #loop #motion", "https://samplelib.com/mp4/sample-10s.mp4", 10),
        new("Slow down", "Stay a little longer. #video #explore", "https://samplelib.com/mp4/sample-15s.mp4", 15)
    ];
}
