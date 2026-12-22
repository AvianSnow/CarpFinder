using System.Linq;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;

namespace Content.Server.Database;

public sealed class MySqlServerDbContext(DbContextOptions<MySqlServerDbContext> options) : ServerDbContext(options)
{
    public static DbContextOptions<MySqlServerDbContext> CreateOptions(string connection)
    {
        var settings = new MySqlConnector.MySqlConnectionStringBuilder(connection);
        if (string.IsNullOrWhiteSpace(settings.Server) || string.IsNullOrWhiteSpace(settings.Database))
            throw new System.ArgumentException("Set Server and Database in database.mysql_connection.");

        return new DbContextOptionsBuilder<MySqlServerDbContext>()
            .UseMySql(settings.ConnectionString, ServerVersion.AutoDetect(settings.ConnectionString))
            .Options;
    }

    protected override void ConfigureConventions(ModelConfigurationBuilder builder)
    {
        // MySQL TIME cannot represent playtimes above 838 hours.
        builder.Properties<System.TimeSpan>().HaveConversion<long>();
    }

    protected override void OnConfiguring(DbContextOptionsBuilder options)
    {
        ((IDbContextOptionsBuilderInfrastructure) options).AddOrUpdateExtension(new SnakeCaseExtension());
    }

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);
        // MySQL rejects SET NULL on the required server_id column.
        modelBuilder.Entity<ConnectionLog>().HasOne(p => p.Server)
            .WithMany(p => p.ConnectionLogs).OnDelete(DeleteBehavior.Restrict);
        modelBuilder.UseCollation("utf8mb4_bin");
        SqliteServerDbContext.ConfigurePortableTypes(modelBuilder);
        modelBuilder.Entity<Profile>().Property(p => p.Markings).HasColumnType("longblob");
        modelBuilder.Entity<Profile>().Property(p => p.OrganMarkings).HasColumnType("longblob");
        modelBuilder.Entity<Profile>().Property(p => p.CfBuild).HasColumnType("longblob");
        modelBuilder.Entity<AdminLog>().Property(p => p.Json).HasColumnType("longtext");
    }

    public override int CountAdminLogs() => AdminLog.Count();
}
