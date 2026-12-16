namespace TrainingService.Application;

/// <summary>Why a request about a PT-forløb (#1331) did not go through; each is the problem details' <c>code</c>.</summary>
public enum TrainingProgramOutcome
{
    /// <summary>It went through.</summary>
    Done,

    /// <summary>The request names no member.</summary>
    MemberIdMissing,

    /// <summary>The træningspas has no start.</summary>
    SessionStartMissing,

    /// <summary>The trainer has already started a PT-forløb with the member.</summary>
    ProgramAlreadyStarted,

    /// <summary>The trainer has no PT-forløb with the member.</summary>
    ProgramNotFound,

    /// <summary>Another request changed the PT-forløb at the same time.</summary>
    ConcurrentChange,

    /// <summary>The trainer's PT-forløb with the member has no such træningspas (#1113).</summary>
    SessionNotFound,

    /// <summary>An exercise lacks a name, a set or a repetition, has a negative load, or there is neither an exercise nor a note (#1113).</summary>
    TrainingDataInvalid,

    /// <summary>There is neither a pulse nor a weight, or one is not above 0 (#1113).</summary>
    HealthDataInvalid,

    /// <summary>The member has not given the trainer their Samtykke now, so no helbredsdata are written (#1113).</summary>
    ConsentNotGiven,
}
