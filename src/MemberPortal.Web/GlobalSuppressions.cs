using System.Diagnostics.CodeAnalysis;

// 'Shared' is a keyword only in Visual Basic. The folder name comes from the issue (#728), and namespaces
// follow the folders (#727), so the namespace keeps it in this C#-only repo.
[assembly: SuppressMessage(
    "Naming",
    "CA1716:Identifiers should not match keywords",
    Scope = "namespace",
    Target = "~N:MemberPortal.Web.Components.Shared",
    Justification = "#728: Components/Shared/ is the folder the issue names (#727: namespaces follow the folders); 'Shared' is a keyword only in VB, which this repo does not use.")]
