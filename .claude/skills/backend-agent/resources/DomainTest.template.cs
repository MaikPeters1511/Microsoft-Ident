// TUnit. Namespaces und Attribute ([Test], [Arguments]) kommen aus den globalen Usings des Pakets.
namespace App.Domain.Tests;

public class [Name]Tests
{
    [Test]
    [Category("Unit")]
    [Arguments("")]
    [Arguments("   ")]
    public async Task Create_WithBlankName_IsRejected(string name)
    {
        // Arrange / Act (GIVEN / WHEN)
        var result = [Name].Create(name);

        // Assert (THEN) – ohne await wird die Assertion nicht ausgeführt
        await Assert.That(result.IsSuccess).IsFalse();
    }
}
