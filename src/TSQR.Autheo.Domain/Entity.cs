namespace TSQR.Autheo.Domain;

/// <summary>
/// Base class for all entities (minimal — autheo domain is kept deliberately
/// thin). Mirrors the conventions used in TSQR.ToolLibrary.Domain so the
/// services feel uniform across the suite.
/// </summary>
public abstract class Entity<TId> where TId : notnull
{
    public TId Id { get; protected set; } = default!;
}