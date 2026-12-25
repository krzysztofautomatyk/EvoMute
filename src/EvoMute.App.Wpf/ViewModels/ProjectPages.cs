using System.Reflection;

namespace EvoMute.Desktop.ViewModels;

public enum ProjectPage
{
    Home,
    Guide,
    Issue,
    Privacy,
    Changes,
    Licence,
}

/// <summary>Addresses that open in the browser. The one of the project comes from the build (Directory.Build.props).</summary>
public static class ProjectPages
{
    private static readonly string Project = typeof(ProjectPages).Assembly
        .GetCustomAttributes<AssemblyMetadataAttribute>().First(a => a.Key == "ProjectPage").Value!;

    public static string AddressOf(ProjectPage page, string language) => page switch
    {
        ProjectPage.Guide => $"{Project}/blob/main/docs/USER_GUIDE{(language == "pl" ? ".pl" : "")}.md",
        ProjectPage.Issue => $"{Project}/issues/new/choose",
        ProjectPage.Privacy => $"{Project}/blob/main/PRIVACY.md",
        ProjectPage.Changes => $"{Project}/blob/main/CHANGELOG.md",
        ProjectPage.Licence => $"{Project}/blob/main/THIRD_PARTY_NOTICES.md",
        _ => Project,
    };
}
