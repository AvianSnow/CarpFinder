using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace Content.Server.Database.Migrations.Postgres
{
    /// <inheritdoc />
    public partial class CFPhylacteryVaults : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "phylactery_vaults",
                columns: table => new
                {
                    phylactery_vaults_id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    user_id = table.Column<Guid>(type: "uuid", nullable: false),
                    class_id = table.Column<string>(type: "text", nullable: false),
                    stored_xp = table.Column<long>(type: "bigint", nullable: false),
                    stored_gold = table.Column<long>(type: "bigint", nullable: false),
                    last_timer_reset_utc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    last_decay_processed_utc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_phylactery_vaults", x => x.phylactery_vaults_id);
                });

            migrationBuilder.CreateIndex(
                name: "IX_phylactery_vaults_user_id_class_id",
                table: "phylactery_vaults",
                columns: new[] { "user_id", "class_id" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "phylactery_vaults");
        }
    }
}
