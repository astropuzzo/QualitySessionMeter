namespace NINA.Plugin.QualitySessionMeter.Models;

public enum CheckState { Passed, Review, Rejected, Learning, NotMeasured, Off }

/// <summary>One of the six things QSM looks at in a frame, with what it measured and the limit in use at that moment.</summary>
public sealed record FrameCheck(string Name, CheckState State, string Value, string Note) {
    public string StateText => State switch {
        CheckState.Passed => "OK",
        CheckState.Review => "Review",
        CheckState.Rejected => "Rejected",
        CheckState.Learning => "Learning",
        CheckState.Off => "Off",
        _ => "No data"
    };
}
