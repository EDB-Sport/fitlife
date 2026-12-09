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
}
