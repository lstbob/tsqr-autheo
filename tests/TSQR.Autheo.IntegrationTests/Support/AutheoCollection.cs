namespace TSQR.Autheo.IntegrationTests;

[CollectionDefinition(Name)]
public sealed class AutheoCollection : ICollectionFixture<AutheoFixture>
{
    public const string Name = "Autheo integration";
}
