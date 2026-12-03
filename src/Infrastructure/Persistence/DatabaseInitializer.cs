using DailyBudget.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Hosting;
using Npgsql;

namespace DailyBudget.Infrastructure.Persistence;

public sealed class DatabaseInitializer(
    UserDbContext userDb,
    AdminDbContext adminDb,
    IConfiguration configuration,
    IHostEnvironment environment)
{
    private static readonly (string Name, string Kind)[] InitialCategories =
    [
        ("Market", "expense"),
        ("Kira ve ev", "expense"),
        ("Faturalar", "expense"),
        ("Ulaşım", "expense"),
        ("Restoran ve kafe", "expense"),
        ("Sağlık", "expense"),
        ("Giyim", "expense"),
        ("Kişisel bakım", "expense"),
        ("Eğlence", "expense"),
        ("Abonelikler", "expense"),
        ("Maaş", "income"),
        ("Ek gelir", "income"),
        ("Yatırım geliri", "income"),
        ("İade ve geri ödeme", "income"),
        ("Diğer", "expense")
    ];

    public async Task InitializeAsync(CancellationToken cancellationToken)
    {
        await EnsureDatabaseExistsAsync(userDb.Database.GetConnectionString(), cancellationToken);
        await EnsureDatabaseExistsAsync(adminDb.Database.GetConnectionString(), cancellationToken);

        await userDb.Database.MigrateAsync(cancellationToken);
        await adminDb.Database.MigrateAsync(cancellationToken);

        if (!await adminDb.CategoryTemplates.AnyAsync(cancellationToken))
        {
            for (var index = 0; index < InitialCategories.Length; index++)
            {
                var (name, kind) = InitialCategories[index];
                adminDb.CategoryTemplates.Add(new CategoryTemplate
                {
                    Name = name,
                    Kind = kind,
                    SortOrder = index
                });
            }

            await adminDb.SaveChangesAsync(cancellationToken);
        }

        var adminEmail = configuration["AdminBootstrap:Email"]?.Trim().ToLowerInvariant();
        var adminPassword = configuration["AdminBootstrap:Password"];
        if (string.IsNullOrWhiteSpace(adminEmail) || string.IsNullOrWhiteSpace(adminPassword))
        {
            if (environment.IsProduction())
            {
                throw new InvalidOperationException(
                    "AdminBootstrap:Email and AdminBootstrap:Password must be configured in production.");
            }
        }
        else
        {
            var existingAdmin = await adminDb.Admins.SingleOrDefaultAsync(x => x.Email == adminEmail, cancellationToken);
            if (existingAdmin is null)
            {
                if (await userDb.Users.AnyAsync(x => x.Email == adminEmail, cancellationToken))
                {
                    throw new InvalidOperationException("The bootstrap administrator email is already used by a user account.");
                }

                adminDb.Admins.Add(new AdminAccount
                {
                    Email = adminEmail,
                    PasswordHash = BCrypt.Net.BCrypt.HashPassword(adminPassword, workFactor: 12)
                });
                await adminDb.SaveChangesAsync(cancellationToken);
            }
        }

        await SeedAdminBudgetWorkspacesAsync(cancellationToken);
    }

    private async Task SeedAdminBudgetWorkspacesAsync(CancellationToken cancellationToken)
    {
        var adminIds = await adminDb.Admins.AsNoTracking()
            .Select(x => x.Id)
            .ToListAsync(cancellationToken);
        if (adminIds.Count == 0)
        {
            return;
        }

        var ownersWithCategories = await userDb.Categories
            .Where(x => adminIds.Contains(x.UserId))
            .Select(x => x.UserId)
            .Distinct()
            .ToListAsync(cancellationToken);
        var initializedOwners = ownersWithCategories.ToHashSet();
        var templates = await adminDb.CategoryTemplates
            .Where(x => x.IsActive)
            .OrderBy(x => x.SortOrder)
            .ToListAsync(cancellationToken);

        foreach (var adminId in adminIds)
        {
            if (initializedOwners.Contains(adminId))
            {
                continue;
            }

            // Admin IDs identify isolated budget workspaces in the user database.
            userDb.Categories.AddRange(templates.Select(template => new BudgetCategory
            {
                UserId = adminId,
                Name = template.Name,
                Kind = template.Kind
            }));
        }

        await userDb.SaveChangesAsync(cancellationToken);
    }

    private static async Task EnsureDatabaseExistsAsync(
        string? connectionString,
        CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(connectionString))
        {
            throw new InvalidOperationException("A database connection string is required to initialize the database.");
        }

        var target = new NpgsqlConnectionStringBuilder(connectionString);
        var databaseName = target.Database;
        if (string.IsNullOrWhiteSpace(databaseName))
        {
            throw new InvalidOperationException("The database name must be set in the connection string.");
        }

        await using var connection = await OpenMaintenanceConnectionAsync(target, cancellationToken);
        if (await DatabaseExistsAsync(connection, databaseName, cancellationToken))
        {
            return;
        }

        var quotedDatabaseName = new NpgsqlCommandBuilder().QuoteIdentifier(databaseName);
        await using var createDatabase = new NpgsqlCommand(
            $"CREATE DATABASE {quotedDatabaseName}",
            connection);

        try
        {
            await createDatabase.ExecuteNonQueryAsync(cancellationToken);
        }
        catch (PostgresException exception) when (exception.SqlState == PostgresErrorCodes.DuplicateDatabase)
        {
            if (!await DatabaseExistsAsync(connection, databaseName, cancellationToken))
            {
                throw;
            }
        }
    }

    private static async Task<NpgsqlConnection> OpenMaintenanceConnectionAsync(
        NpgsqlConnectionStringBuilder target,
        CancellationToken cancellationToken)
    {
        PostgresException? lastMissingDatabaseException = null;

        foreach (var maintenanceDatabase in new[] { "neondb", "postgres" })
        {
            var maintenance = new NpgsqlConnectionStringBuilder(target.ConnectionString)
            {
                Database = maintenanceDatabase
            };
            var connection = new NpgsqlConnection(maintenance.ConnectionString);

            try
            {
                await connection.OpenAsync(cancellationToken);
                return connection;
            }
            catch (PostgresException exception) when (exception.SqlState == PostgresErrorCodes.InvalidCatalogName)
            {
                lastMissingDatabaseException = exception;
                await connection.DisposeAsync();
            }
            catch
            {
                await connection.DisposeAsync();
                throw;
            }
        }

        throw new InvalidOperationException(
            "Could not connect to either maintenance database 'neondb' or 'postgres' to create the configured database.",
            lastMissingDatabaseException);
    }

    private static async Task<bool> DatabaseExistsAsync(
        NpgsqlConnection connection,
        string databaseName,
        CancellationToken cancellationToken)
    {
        await using var command = new NpgsqlCommand(
            "SELECT EXISTS (SELECT 1 FROM pg_database WHERE datname = @databaseName)",
            connection);
        command.Parameters.AddWithValue("databaseName", databaseName);
        return await command.ExecuteScalarAsync(cancellationToken) is true;
    }
}
