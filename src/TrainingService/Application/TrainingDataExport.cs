using TrainingService.Domain;

namespace TrainingService.Application;

/// <summary>All of a member's PT-forløb with their træningsdata and helbredsdata, exported for the member (#1114).</summary>
/// <param name="MemberId">The member.</param>
/// <param name="ExportedAt">When it was exported, and the read logged.</param>
/// <param name="Programs">The member's PT-forløb, the first started first.</param>
public sealed record TrainingDataExport(Guid MemberId, DateTimeOffset ExportedAt, IReadOnlyList<TrainingProgram> Programs);
