namespace ShivaRescue.Domain;

/// <summary>Outcome of one diagnostic check, ordered from least to most severe where it matters.</summary>
public enum FindingStatus
{
    /// <summary>Check passed; nothing to do.</summary>
    Pass,

    /// <summary>Information only, or a follow-up test is recommended.</summary>
    Info,

    /// <summary>Something was detected that is neither good nor bad (for example, an OEM key).</summary>
    Detected,

    /// <summary>Worn or degraded, but still working.</summary>
    Degraded,

    /// <summary>A repair is needed (for example, a broken boot configuration).</summary>
    Repair,

    /// <summary>Failure or imminent failure; protect data first.</summary>
    Critical,

    /// <summary>The check could not run (missing tool, no permission, timeout).</summary>
    Error,
}

/// <summary>
/// How much an action can change a customer device. Decides which approval is required
/// (development plan, section 8).
/// </summary>
public enum SafetyClass
{
    /// <summary>R: reads only; customer storage is unchanged.</summary>
    Read,

    /// <summary>C: copies data to technician storage; the source is unchanged.</summary>
    CopyOut,

    /// <summary>W: changes the customer device, but reversibly.</summary>
    Write,

    /// <summary>D: irreversible (repartition, reinstall, erase).</summary>
    Destructive,
}

/// <summary>What the customer has consented to for this job.</summary>
public enum ConsentScope
{
    Diagnose,
    CopyData,
    RemoteSession,
}

/// <summary>The six workflow stages. A job only moves forward, one stage at a time.</summary>
public enum JobStage
{
    Intake,
    Diagnose,
    Plan,
    Approve,
    Repair,
    Deliver,
}
