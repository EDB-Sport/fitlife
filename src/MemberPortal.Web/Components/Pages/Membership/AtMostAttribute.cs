using System.ComponentModel.DataAnnotations;

namespace MemberPortal.Web.Components.Pages.Membership;

/// <summary>
/// A whole number no larger than <see cref="Maximum"/>, with a message of its own: <see cref="RangeAttribute"/> gives the
/// lower and the upper bound one message, and the pause form names them apart (#1108). An empty field is valid here, as
/// <see cref="RequiredAttribute"/> says that.
/// </summary>
/// <param name="maximum">The largest number allowed.</param>
[AttributeUsage(AttributeTargets.Property)]
internal sealed class AtMostAttribute(int maximum) : ValidationAttribute
{
    /// <summary>Gets the largest number allowed.</summary>
    public int Maximum { get; } = maximum;

    /// <inheritdoc />
    public override bool IsValid(object? value)
    {
        return value is not int number || number <= Maximum;
    }
}
