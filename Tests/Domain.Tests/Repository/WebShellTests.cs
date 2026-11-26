namespace App.Domain.Tests.Repository;

public class WebShellTests
{
    // Bestätigungs- und Reset-Links tragen Tokens in der Adresse.
    [Test]
    public async Task Frontend_SendsNoReferrer() => await Assert.That(RepositoryFiles.Read("src/web/src/index.html"))
        .Contains("<meta name=\"referrer\" content=\"no-referrer\">");
}
