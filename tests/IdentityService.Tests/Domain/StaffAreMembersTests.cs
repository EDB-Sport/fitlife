using IdentityService.Domain;

namespace IdentityService.Tests.Domain;

/// <summary>
/// Staff are always members (#1140): an account that holds Træner or Admin also holds Medlem, so staff reserve like any Medlem.
/// </summary>
public sealed class StaffAreMembersTests
{
    private const string Email = "staff@fitlife.example";
    private const string PasswordHash = "AQAAAAIAAYagAAAAEhash";

    [TestCase("Træner")]
    [TestCase("Admin")]
    public void Create_WithAStaffRole_AlsoHoldsMedlem(string role)
    {
        // Act
        var account = Account.Create(Email, PasswordHash, Role.FromName(role));

        // Assert
        Assert.That(account.Roles, Is.EquivalentTo(new[] { Role.FromName(role), Role.Medlem }));
    }

    [TestCase("Træner")]
    [TestCase("Admin")]
    public void GiveRole_AStaffRoleToAMedlem_KeepsMedlem(string role)
    {
        // Arrange
        var account = Account.Create(Email, PasswordHash);

        // Act
        account.GiveRole(Role.FromName(role));

        // Assert
        Assert.That(account.Roles, Is.EquivalentTo(new[] { Role.Medlem, Role.FromName(role) }));
    }

    [Test]
    public void TakeRole_MedlemFromStaff_KeepsIt()
    {
        // Arrange
        var account = Account.Create(Email, PasswordHash, Role.Traener);

        // Act
        RoleChange change = account.TakeRole(Role.Medlem);

        // Assert
        Assert.That((change, account.Roles.Contains(Role.Medlem)), Is.EqualTo((RoleChange.MedlemKeptForStaff, true)));
    }

    [Test]
    public void TakeRole_TraenerFromStaff_KeepsMedlem()
    {
        // Arrange
        var account = Account.Create(Email, PasswordHash, Role.Traener);

        // Act
        RoleChange change = account.TakeRole(Role.Traener);

        // Assert
        Assert.That((change, account.Roles), Is.EqualTo((RoleChange.Changed, new[] { Role.Medlem })));
    }
}
