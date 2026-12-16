namespace TrainingService.Api;

/// <summary>
/// The member's export of all their træningsdata and helbredsdata (#1114): every PT-forløb with its træningspas, as JSON, to keep
/// or take to another app.
/// </summary>
/// <param name="MemberId">The member.</param>
/// <param name="ExportedAt">When the export was made; the read is logged with this time.</param>
/// <param name="TrainingPrograms">The member's PT-forløb, the first started first, each træningspas with its data.</param>
public sealed record TrainingDataExportResponse(Guid MemberId, DateTimeOffset ExportedAt, IReadOnlyList<TrainingProgramResponse> TrainingPrograms);
