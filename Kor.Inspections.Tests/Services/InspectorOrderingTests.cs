using Kor.Inspections.App.Data.Models;
using Kor.Inspections.App.Services;

namespace Kor.Inspections.Tests.Services;

public class InspectorOrderingTests
{
    private static Inspector Person(string name, string email) =>
        new() { DisplayName = name, Email = email };

    private static readonly Inspector[] Everyone =
    [
        Person("Tyler Viesulas", "tviesulas@korstructural.com"),
        Person("Griffin Dow", "gdow@korstructural.com"),
        Person("Ken Rodgers", "KRodgers@korstructural.com"),
        Person("Andrea Neuviale", "andrean@korstructural.com"),
    ];

    [Fact]
    public void ForAssignment_PutsListedInspectorsFirstThenTheRestByName()
    {
        var names = InspectorOrdering
            .ForAssignment(Everyone, ["krodgers@korstructural.com", "tviesulas@korstructural.com"])
            .Select(i => i.DisplayName)
            .ToArray();

        Assert.Equal(new[] { "Ken Rodgers", "Tyler Viesulas", "Andrea Neuviale", "Griffin Dow" }, names);
    }

    [Fact]
    public void ForAssignment_ListedEmailNotPresent_IsIgnoredAndNobodyIsLost()
    {
        var names = InspectorOrdering
            .ForAssignment(Everyone, ["left@korstructural.com"])
            .Select(i => i.DisplayName)
            .ToArray();

        Assert.Equal(new[] { "Andrea Neuviale", "Griffin Dow", "Ken Rodgers", "Tyler Viesulas" }, names);
    }
}
