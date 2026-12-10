using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Content.Server.Database.Migrations.Sqlite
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
                    phylactery_vaults_id = table.Column<int>(type: "INTEGER", nullable: false)
                        .Annotation("Sqlite:Autoincrement", true),
                    user_id = table.Column<Guid>(type: "TEXT", nullable: false),
                    class_id = table.Column<string>(type: "TEXT", nullable: false),
                    stored_xp = table.Column<long>(type: "INTEGER", nullable: false),
                    stored_gold = table.Column<long>(type: "INTEGER", nullable: false),
                    last_timer_reset_utc = table.Column<DateTime>(type: "TEXT", nullable: false),
                    last_decay_processed_utc = table.Column<DateTime>(type: "TEXT", nullable: false)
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
