using Microsoft.EntityFrameworkCore;

namespace TurnBasedGame.GameService.Integration.Tests;

/// <summary>
/// The database names of the keys and indexes the model names by convention, read from the model rather than typed — so a
/// test of a plan or of a violation names the very index the migration created.
/// </summary>
internal static class ModelIndexes
{
    /// <summary>The entity's index on exactly these properties, in this order.</summary>
    public static string On<TEntity>(DbContext db, params string[] properties) =>
        db.Model.FindEntityType(typeof(TEntity))!.GetIndexes()
            .Single(index => index.Properties.Select(property => property.Name).SequenceEqual(properties))
            .GetDatabaseName()!;

    /// <summary>The entity's primary key.</summary>
    public static string PrimaryKeyOf<TEntity>(DbContext db) =>
        db.Model.FindEntityType(typeof(TEntity))!.FindPrimaryKey()!.GetName()!;
}
