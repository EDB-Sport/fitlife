using MongoDB.Bson;
using MongoDB.Bson.Serialization.Attributes;

namespace IdentityService.Repositories;

/// <summary>How a <see cref="Domain.PasswordResetLink"/> is stored. Only the repository maps to and from it.</summary>
internal sealed class PasswordResetLinkDocument
{
    /// <summary>The link's id, stored as a standard UUID.</summary>
    [BsonGuidRepresentation(GuidRepresentation.Standard)]
    public Guid Id { get; set; }

    /// <summary>The id of the account whose password the link sets.</summary>
    [BsonGuidRepresentation(GuidRepresentation.Standard)]
    public Guid AccountId { get; set; }

    /// <summary>The hash of the token. A unique index finds the link by it.</summary>
    public string TokenHash { get; set; } = string.Empty;

    /// <summary>From when the link can no longer be used, in UTC.</summary>
    public DateTime ExpiresAt { get; set; }

    /// <summary>When the link was used, in UTC, or <see langword="null"/> while it is unused.</summary>
    public DateTime? UsedAt { get; set; }
}
