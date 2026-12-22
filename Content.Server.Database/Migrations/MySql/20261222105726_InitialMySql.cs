using System;
using Microsoft.EntityFrameworkCore.Metadata;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Content.Server.Database.Migrations.MySql
{
    /// <inheritdoc />
    public partial class InitialMySql : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "admin_rank",
                columns: table => new
                {
                    admin_rank_id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("MySql:ValueGenerationStrategy", MySqlValueGenerationStrategy.IdentityColumn),
                    name = table.Column<string>(type: "longtext", nullable: false, collation: "utf8mb4_bin")
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_admin_rank", x => x.admin_rank_id);
                })
                .Annotation("Relational:Collation", "utf8mb4_bin");

            migrationBuilder.CreateTable(
                name: "assigned_user_id",
                columns: table => new
                {
                    assigned_user_id_id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("MySql:ValueGenerationStrategy", MySqlValueGenerationStrategy.IdentityColumn),
                    user_name = table.Column<string>(type: "varchar(255)", nullable: false, collation: "utf8mb4_bin"),
                    user_id = table.Column<Guid>(type: "char(36)", nullable: false, collation: "ascii_general_ci")
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_assigned_user_id", x => x.assigned_user_id_id);
                })
                .Annotation("Relational:Collation", "utf8mb4_bin");

            migrationBuilder.CreateTable(
                name: "ban_template",
                columns: table => new
                {
                    ban_template_id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("MySql:ValueGenerationStrategy", MySqlValueGenerationStrategy.IdentityColumn),
                    title = table.Column<string>(type: "longtext", nullable: false, collation: "utf8mb4_bin"),
                    length = table.Column<long>(type: "bigint", nullable: false),
                    reason = table.Column<string>(type: "longtext", nullable: false, collation: "utf8mb4_bin"),
                    exempt_flags = table.Column<int>(type: "int", nullable: false),
                    severity = table.Column<int>(type: "int", nullable: false),
                    auto_delete = table.Column<bool>(type: "tinyint(1)", nullable: false),
                    hidden = table.Column<bool>(type: "tinyint(1)", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ban_template", x => x.ban_template_id);
                })
                .Annotation("Relational:Collation", "utf8mb4_bin");

            migrationBuilder.CreateTable(
                name: "blacklist",
                columns: table => new
                {
                    user_id = table.Column<Guid>(type: "char(36)", nullable: false, collation: "ascii_general_ci")
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_blacklist", x => x.user_id);
                })
                .Annotation("Relational:Collation", "utf8mb4_bin");

            migrationBuilder.CreateTable(
                name: "ipintel_cache",
                columns: table => new
                {
                    ipintel_cache_id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("MySql:ValueGenerationStrategy", MySqlValueGenerationStrategy.IdentityColumn),
                    address = table.Column<string>(type: "varchar(45)", nullable: false, collation: "utf8mb4_bin"),
                    time = table.Column<DateTime>(type: "datetime(6)", nullable: false),
                    score = table.Column<float>(type: "float", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ipintel_cache", x => x.ipintel_cache_id);
                })
                .Annotation("Relational:Collation", "utf8mb4_bin");

            migrationBuilder.CreateTable(
                name: "phylactery_vaults",
                columns: table => new
                {
                    phylactery_vaults_id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("MySql:ValueGenerationStrategy", MySqlValueGenerationStrategy.IdentityColumn),
                    user_id = table.Column<Guid>(type: "char(36)", nullable: false, collation: "ascii_general_ci"),
                    class_id = table.Column<string>(type: "varchar(255)", nullable: false, collation: "utf8mb4_bin"),
                    stored_xp = table.Column<long>(type: "bigint", nullable: false),
                    stored_gold = table.Column<long>(type: "bigint", nullable: false),
                    last_timer_reset_utc = table.Column<DateTime>(type: "datetime(6)", nullable: false),
                    last_decay_processed_utc = table.Column<DateTime>(type: "datetime(6)", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_phylactery_vaults", x => x.phylactery_vaults_id);
                })
                .Annotation("Relational:Collation", "utf8mb4_bin");

            migrationBuilder.CreateTable(
                name: "play_time",
                columns: table => new
                {
                    play_time_id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("MySql:ValueGenerationStrategy", MySqlValueGenerationStrategy.IdentityColumn),
                    player_id = table.Column<Guid>(type: "char(36)", nullable: false, collation: "ascii_general_ci"),
                    tracker = table.Column<string>(type: "varchar(255)", nullable: false, collation: "utf8mb4_bin"),
                    time_spent = table.Column<long>(type: "bigint", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_play_time", x => x.play_time_id);
                })
                .Annotation("Relational:Collation", "utf8mb4_bin");

            migrationBuilder.CreateTable(
                name: "player",
                columns: table => new
                {
                    player_id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("MySql:ValueGenerationStrategy", MySqlValueGenerationStrategy.IdentityColumn),
                    user_id = table.Column<Guid>(type: "char(36)", nullable: false, collation: "ascii_general_ci"),
                    first_seen_time = table.Column<DateTime>(type: "datetime(6)", nullable: false),
                    last_seen_user_name = table.Column<string>(type: "varchar(255)", nullable: false, collation: "utf8mb4_bin"),
                    last_seen_time = table.Column<DateTime>(type: "datetime(6)", nullable: false),
                    last_seen_address = table.Column<string>(type: "longtext", nullable: false, collation: "utf8mb4_bin"),
                    last_seen_hwid = table.Column<byte[]>(type: "longblob", nullable: true),
                    last_seen_hwid_type = table.Column<int>(type: "int", nullable: true, defaultValue: 0),
                    last_read_rules = table.Column<DateTime>(type: "datetime(6)", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_player", x => x.player_id);
                    table.UniqueConstraint("ak_player_user_id", x => x.user_id);
                })
                .Annotation("Relational:Collation", "utf8mb4_bin");

            migrationBuilder.CreateTable(
                name: "preference",
                columns: table => new
                {
                    preference_id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("MySql:ValueGenerationStrategy", MySqlValueGenerationStrategy.IdentityColumn),
                    user_id = table.Column<Guid>(type: "char(36)", nullable: false, collation: "ascii_general_ci"),
                    selected_character_slot = table.Column<int>(type: "int", nullable: false),
                    admin_ooc_color = table.Column<string>(type: "longtext", nullable: false, collation: "utf8mb4_bin"),
                    construction_favorites = table.Column<string>(type: "longtext", nullable: false, collation: "utf8mb4_bin")
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_preference", x => x.preference_id);
                })
                .Annotation("Relational:Collation", "utf8mb4_bin");

            migrationBuilder.CreateTable(
                name: "server",
                columns: table => new
                {
                    server_id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("MySql:ValueGenerationStrategy", MySqlValueGenerationStrategy.IdentityColumn),
                    name = table.Column<string>(type: "longtext", nullable: false, collation: "utf8mb4_bin")
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_server", x => x.server_id);
                })
                .Annotation("Relational:Collation", "utf8mb4_bin");

            migrationBuilder.CreateTable(
                name: "server_ban_exemption",
                columns: table => new
                {
                    user_id = table.Column<Guid>(type: "char(36)", nullable: false, collation: "ascii_general_ci"),
                    flags = table.Column<int>(type: "int", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_server_ban_exemption", x => x.user_id);
                    table.CheckConstraint("FlagsNotZero", "flags != 0");
                })
                .Annotation("Relational:Collation", "utf8mb4_bin");

            migrationBuilder.CreateTable(
                name: "uploaded_resource_log",
                columns: table => new
                {
                    uploaded_resource_log_id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("MySql:ValueGenerationStrategy", MySqlValueGenerationStrategy.IdentityColumn),
                    date = table.Column<DateTime>(type: "datetime(6)", nullable: false),
                    user_id = table.Column<Guid>(type: "char(36)", nullable: false, collation: "ascii_general_ci"),
                    path = table.Column<string>(type: "longtext", nullable: false, collation: "utf8mb4_bin"),
                    data = table.Column<byte[]>(type: "longblob", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_uploaded_resource_log", x => x.uploaded_resource_log_id);
                })
                .Annotation("Relational:Collation", "utf8mb4_bin");

            migrationBuilder.CreateTable(
                name: "whitelist",
                columns: table => new
                {
                    user_id = table.Column<Guid>(type: "char(36)", nullable: false, collation: "ascii_general_ci")
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_whitelist", x => x.user_id);
                })
                .Annotation("Relational:Collation", "utf8mb4_bin");

            migrationBuilder.CreateTable(
                name: "admin",
                columns: table => new
                {
                    user_id = table.Column<Guid>(type: "char(36)", nullable: false, collation: "ascii_general_ci"),
                    title = table.Column<string>(type: "longtext", nullable: true, collation: "utf8mb4_bin"),
                    deadminned = table.Column<bool>(type: "tinyint(1)", nullable: false),
                    suspended = table.Column<bool>(type: "tinyint(1)", nullable: false),
                    admin_rank_id = table.Column<int>(type: "int", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_admin", x => x.user_id);
                    table.ForeignKey(
                        name: "FK_admin_admin_rank_admin_rank_id",
                        column: x => x.admin_rank_id,
                        principalTable: "admin_rank",
                        principalColumn: "admin_rank_id",
                        onDelete: ReferentialAction.SetNull);
                })
                .Annotation("Relational:Collation", "utf8mb4_bin");

            migrationBuilder.CreateTable(
                name: "admin_rank_flag",
                columns: table => new
                {
                    admin_rank_flag_id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("MySql:ValueGenerationStrategy", MySqlValueGenerationStrategy.IdentityColumn),
                    flag = table.Column<string>(type: "varchar(255)", nullable: false, collation: "utf8mb4_bin"),
                    admin_rank_id = table.Column<int>(type: "int", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_admin_rank_flag", x => x.admin_rank_flag_id);
                    table.ForeignKey(
                        name: "FK_admin_rank_flag_admin_rank_admin_rank_id",
                        column: x => x.admin_rank_id,
                        principalTable: "admin_rank",
                        principalColumn: "admin_rank_id",
                        onDelete: ReferentialAction.Cascade);
                })
                .Annotation("Relational:Collation", "utf8mb4_bin");

            migrationBuilder.CreateTable(
                name: "ban",
                columns: table => new
                {
                    ban_id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("MySql:ValueGenerationStrategy", MySqlValueGenerationStrategy.IdentityColumn),
                    type = table.Column<byte>(type: "tinyint unsigned", nullable: false),
                    playtime_at_note = table.Column<long>(type: "bigint", nullable: false),
                    ban_time = table.Column<DateTime>(type: "datetime(6)", nullable: false),
                    expiration_time = table.Column<DateTime>(type: "datetime(6)", nullable: true),
                    reason = table.Column<string>(type: "longtext", nullable: false, collation: "utf8mb4_bin"),
                    severity = table.Column<int>(type: "int", nullable: false),
                    banning_admin = table.Column<Guid>(type: "char(36)", nullable: true, collation: "ascii_general_ci"),
                    last_edited_by_id = table.Column<Guid>(type: "char(36)", nullable: true, collation: "ascii_general_ci"),
                    last_edited_at = table.Column<DateTime>(type: "datetime(6)", nullable: true),
                    exempt_flags = table.Column<int>(type: "int", nullable: false),
                    auto_delete = table.Column<bool>(type: "tinyint(1)", nullable: false),
                    hidden = table.Column<bool>(type: "tinyint(1)", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ban", x => x.ban_id);
                    table.CheckConstraint("NoExemptOnRoleBan", "type = 0 OR exempt_flags = 0");
                    table.ForeignKey(
                        name: "FK_ban_player_banning_admin",
                        column: x => x.banning_admin,
                        principalTable: "player",
                        principalColumn: "user_id",
                        onDelete: ReferentialAction.SetNull);
                    table.ForeignKey(
                        name: "FK_ban_player_last_edited_by_id",
                        column: x => x.last_edited_by_id,
                        principalTable: "player",
                        principalColumn: "user_id",
                        onDelete: ReferentialAction.SetNull);
                })
                .Annotation("Relational:Collation", "utf8mb4_bin");

            migrationBuilder.CreateTable(
                name: "role_whitelists",
                columns: table => new
                {
                    player_user_id = table.Column<Guid>(type: "char(36)", nullable: false, collation: "ascii_general_ci"),
                    role_id = table.Column<string>(type: "varchar(255)", nullable: false, collation: "utf8mb4_bin")
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_role_whitelists", x => new { x.player_user_id, x.role_id });
                    table.ForeignKey(
                        name: "FK_role_whitelists_player_player_user_id",
                        column: x => x.player_user_id,
                        principalTable: "player",
                        principalColumn: "user_id",
                        onDelete: ReferentialAction.Cascade);
                })
                .Annotation("Relational:Collation", "utf8mb4_bin");

            migrationBuilder.CreateTable(
                name: "profile",
                columns: table => new
                {
                    profile_id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("MySql:ValueGenerationStrategy", MySqlValueGenerationStrategy.IdentityColumn),
                    slot = table.Column<int>(type: "int", nullable: false),
                    char_name = table.Column<string>(type: "longtext", nullable: false, collation: "utf8mb4_bin"),
                    flavor_text = table.Column<string>(type: "longtext", nullable: false, collation: "utf8mb4_bin"),
                    age = table.Column<int>(type: "int", nullable: false),
                    sex = table.Column<string>(type: "longtext", nullable: false, collation: "utf8mb4_bin"),
                    voice = table.Column<string>(type: "longtext", nullable: true, collation: "utf8mb4_bin"),
                    gender = table.Column<string>(type: "longtext", nullable: false, collation: "utf8mb4_bin"),
                    species = table.Column<string>(type: "longtext", nullable: false, collation: "utf8mb4_bin"),
                    organ_markings = table.Column<byte[]>(type: "longblob", nullable: true),
                    markings = table.Column<byte[]>(type: "longblob", nullable: true),
                    hair_name = table.Column<string>(type: "longtext", nullable: false, collation: "utf8mb4_bin"),
                    hair_color = table.Column<string>(type: "longtext", nullable: false, collation: "utf8mb4_bin"),
                    facial_hair_name = table.Column<string>(type: "longtext", nullable: false, collation: "utf8mb4_bin"),
                    facial_hair_color = table.Column<string>(type: "longtext", nullable: false, collation: "utf8mb4_bin"),
                    eye_color = table.Column<string>(type: "longtext", nullable: false, collation: "utf8mb4_bin"),
                    skin_color = table.Column<string>(type: "longtext", nullable: false, collation: "utf8mb4_bin"),
                    spawn_priority = table.Column<int>(type: "int", nullable: false),
                    cf_build = table.Column<byte[]>(type: "longblob", nullable: true),
                    pref_unavailable = table.Column<int>(type: "int", nullable: false),
                    preference_id = table.Column<int>(type: "int", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_profile", x => x.profile_id);
                    table.ForeignKey(
                        name: "FK_profile_preference_preference_id",
                        column: x => x.preference_id,
                        principalTable: "preference",
                        principalColumn: "preference_id",
                        onDelete: ReferentialAction.Cascade);
                })
                .Annotation("Relational:Collation", "utf8mb4_bin");

            migrationBuilder.CreateTable(
                name: "connection_log",
                columns: table => new
                {
                    connection_log_id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("MySql:ValueGenerationStrategy", MySqlValueGenerationStrategy.IdentityColumn),
                    user_id = table.Column<Guid>(type: "char(36)", nullable: false, collation: "ascii_general_ci"),
                    user_name = table.Column<string>(type: "longtext", nullable: false, collation: "utf8mb4_bin"),
                    time = table.Column<DateTime>(type: "datetime(6)", nullable: false),
                    address = table.Column<string>(type: "varchar(45)", nullable: false, collation: "utf8mb4_bin"),
                    hwid = table.Column<byte[]>(type: "longblob", nullable: true),
                    hwid_type = table.Column<int>(type: "int", nullable: true, defaultValue: 0),
                    denied = table.Column<byte>(type: "tinyint unsigned", nullable: true),
                    server_id = table.Column<int>(type: "int", nullable: false, defaultValue: 0),
                    trust = table.Column<float>(type: "float", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_connection_log", x => x.connection_log_id);
                    table.ForeignKey(
                        name: "FK_connection_log_server_server_id",
                        column: x => x.server_id,
                        principalTable: "server",
                        principalColumn: "server_id",
                        onDelete: ReferentialAction.Restrict);
                })
                .Annotation("Relational:Collation", "utf8mb4_bin");

            migrationBuilder.CreateTable(
                name: "round",
                columns: table => new
                {
                    round_id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("MySql:ValueGenerationStrategy", MySqlValueGenerationStrategy.IdentityColumn),
                    start_date = table.Column<DateTime>(type: "datetime(6)", nullable: true),
                    server_id = table.Column<int>(type: "int", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_round", x => x.round_id);
                    table.ForeignKey(
                        name: "FK_round_server_server_id",
                        column: x => x.server_id,
                        principalTable: "server",
                        principalColumn: "server_id",
                        onDelete: ReferentialAction.Cascade);
                })
                .Annotation("Relational:Collation", "utf8mb4_bin");

            migrationBuilder.CreateTable(
                name: "admin_flag",
                columns: table => new
                {
                    admin_flag_id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("MySql:ValueGenerationStrategy", MySqlValueGenerationStrategy.IdentityColumn),
                    flag = table.Column<string>(type: "varchar(255)", nullable: false, collation: "utf8mb4_bin"),
                    negative = table.Column<bool>(type: "tinyint(1)", nullable: false),
                    admin_id = table.Column<Guid>(type: "char(36)", nullable: false, collation: "ascii_general_ci")
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_admin_flag", x => x.admin_flag_id);
                    table.ForeignKey(
                        name: "FK_admin_flag_admin_admin_id",
                        column: x => x.admin_id,
                        principalTable: "admin",
                        principalColumn: "user_id",
                        onDelete: ReferentialAction.Cascade);
                })
                .Annotation("Relational:Collation", "utf8mb4_bin");

            migrationBuilder.CreateTable(
                name: "ban_address",
                columns: table => new
                {
                    ban_address_id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("MySql:ValueGenerationStrategy", MySqlValueGenerationStrategy.IdentityColumn),
                    address = table.Column<string>(type: "TEXT", nullable: false, collation: "utf8mb4_bin"),
                    ban_id = table.Column<int>(type: "int", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ban_address", x => x.ban_address_id);
                    table.ForeignKey(
                        name: "FK_ban_address_ban_ban_id",
                        column: x => x.ban_id,
                        principalTable: "ban",
                        principalColumn: "ban_id",
                        onDelete: ReferentialAction.Cascade);
                })
                .Annotation("Relational:Collation", "utf8mb4_bin");

            migrationBuilder.CreateTable(
                name: "ban_hwid",
                columns: table => new
                {
                    ban_hwid_id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("MySql:ValueGenerationStrategy", MySqlValueGenerationStrategy.IdentityColumn),
                    hwid = table.Column<byte[]>(type: "longblob", nullable: false),
                    hwid_type = table.Column<int>(type: "int", nullable: false),
                    ban_id = table.Column<int>(type: "int", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ban_hwid", x => x.ban_hwid_id);
                    table.ForeignKey(
                        name: "FK_ban_hwid_ban_ban_id",
                        column: x => x.ban_id,
                        principalTable: "ban",
                        principalColumn: "ban_id",
                        onDelete: ReferentialAction.Cascade);
                })
                .Annotation("Relational:Collation", "utf8mb4_bin");

            migrationBuilder.CreateTable(
                name: "ban_player",
                columns: table => new
                {
                    ban_player_id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("MySql:ValueGenerationStrategy", MySqlValueGenerationStrategy.IdentityColumn),
                    user_id = table.Column<Guid>(type: "char(36)", nullable: false, collation: "ascii_general_ci"),
                    ban_id = table.Column<int>(type: "int", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ban_player", x => x.ban_player_id);
                    table.ForeignKey(
                        name: "FK_ban_player_ban_ban_id",
                        column: x => x.ban_id,
                        principalTable: "ban",
                        principalColumn: "ban_id",
                        onDelete: ReferentialAction.Cascade);
                })
                .Annotation("Relational:Collation", "utf8mb4_bin");

            migrationBuilder.CreateTable(
                name: "ban_role",
                columns: table => new
                {
                    ban_role_id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("MySql:ValueGenerationStrategy", MySqlValueGenerationStrategy.IdentityColumn),
                    role_type = table.Column<string>(type: "varchar(255)", nullable: false, collation: "utf8mb4_bin"),
                    role_id = table.Column<string>(type: "varchar(255)", nullable: false, collation: "utf8mb4_bin"),
                    ban_id = table.Column<int>(type: "int", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ban_role", x => x.ban_role_id);
                    table.ForeignKey(
                        name: "FK_ban_role_ban_ban_id",
                        column: x => x.ban_id,
                        principalTable: "ban",
                        principalColumn: "ban_id",
                        onDelete: ReferentialAction.Cascade);
                })
                .Annotation("Relational:Collation", "utf8mb4_bin");

            migrationBuilder.CreateTable(
                name: "unban",
                columns: table => new
                {
                    unban_id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("MySql:ValueGenerationStrategy", MySqlValueGenerationStrategy.IdentityColumn),
                    ban_id = table.Column<int>(type: "int", nullable: false),
                    unbanning_admin = table.Column<Guid>(type: "char(36)", nullable: true, collation: "ascii_general_ci"),
                    unban_time = table.Column<DateTime>(type: "datetime(6)", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_unban", x => x.unban_id);
                    table.ForeignKey(
                        name: "FK_unban_ban_ban_id",
                        column: x => x.ban_id,
                        principalTable: "ban",
                        principalColumn: "ban_id",
                        onDelete: ReferentialAction.Cascade);
                })
                .Annotation("Relational:Collation", "utf8mb4_bin");

            migrationBuilder.CreateTable(
                name: "antag",
                columns: table => new
                {
                    antag_id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("MySql:ValueGenerationStrategy", MySqlValueGenerationStrategy.IdentityColumn),
                    profile_id = table.Column<int>(type: "int", nullable: false),
                    antag_name = table.Column<string>(type: "varchar(255)", nullable: false, collation: "utf8mb4_bin")
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_antag", x => x.antag_id);
                    table.ForeignKey(
                        name: "FK_antag_profile_profile_id",
                        column: x => x.profile_id,
                        principalTable: "profile",
                        principalColumn: "profile_id",
                        onDelete: ReferentialAction.Cascade);
                })
                .Annotation("Relational:Collation", "utf8mb4_bin");

            migrationBuilder.CreateTable(
                name: "job",
                columns: table => new
                {
                    job_id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("MySql:ValueGenerationStrategy", MySqlValueGenerationStrategy.IdentityColumn),
                    profile_id = table.Column<int>(type: "int", nullable: false),
                    job_name = table.Column<string>(type: "varchar(255)", nullable: false, collation: "utf8mb4_bin"),
                    priority = table.Column<int>(type: "int", nullable: false),
                    high_priority_profile = table.Column<int>(type: "int", nullable: true, computedColumnSql: "CASE WHEN priority = 3 THEN profile_id ELSE NULL END")
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_job", x => x.job_id);
                    table.ForeignKey(
                        name: "FK_job_profile_profile_id",
                        column: x => x.profile_id,
                        principalTable: "profile",
                        principalColumn: "profile_id",
                        onDelete: ReferentialAction.Cascade);
                })
                .Annotation("Relational:Collation", "utf8mb4_bin");

            migrationBuilder.CreateTable(
                name: "profile_role_loadout",
                columns: table => new
                {
                    profile_role_loadout_id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("MySql:ValueGenerationStrategy", MySqlValueGenerationStrategy.IdentityColumn),
                    profile_id = table.Column<int>(type: "int", nullable: false),
                    role_name = table.Column<string>(type: "longtext", nullable: false, collation: "utf8mb4_bin"),
                    entity_name = table.Column<string>(type: "varchar(256)", maxLength: 256, nullable: true, collation: "utf8mb4_bin")
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_profile_role_loadout", x => x.profile_role_loadout_id);
                    table.ForeignKey(
                        name: "FK_profile_role_loadout_profile_profile_id",
                        column: x => x.profile_id,
                        principalTable: "profile",
                        principalColumn: "profile_id",
                        onDelete: ReferentialAction.Cascade);
                })
                .Annotation("Relational:Collation", "utf8mb4_bin");

            migrationBuilder.CreateTable(
                name: "trait",
                columns: table => new
                {
                    trait_id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("MySql:ValueGenerationStrategy", MySqlValueGenerationStrategy.IdentityColumn),
                    profile_id = table.Column<int>(type: "int", nullable: false),
                    trait_name = table.Column<string>(type: "varchar(255)", nullable: false, collation: "utf8mb4_bin")
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_trait", x => x.trait_id);
                    table.ForeignKey(
                        name: "FK_trait_profile_profile_id",
                        column: x => x.profile_id,
                        principalTable: "profile",
                        principalColumn: "profile_id",
                        onDelete: ReferentialAction.Cascade);
                })
                .Annotation("Relational:Collation", "utf8mb4_bin");

            migrationBuilder.CreateTable(
                name: "server_ban_hit",
                columns: table => new
                {
                    server_ban_hit_id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("MySql:ValueGenerationStrategy", MySqlValueGenerationStrategy.IdentityColumn),
                    ban_id = table.Column<int>(type: "int", nullable: false),
                    connection_id = table.Column<int>(type: "int", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_server_ban_hit", x => x.server_ban_hit_id);
                    table.ForeignKey(
                        name: "FK_server_ban_hit_ban_ban_id",
                        column: x => x.ban_id,
                        principalTable: "ban",
                        principalColumn: "ban_id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_server_ban_hit_connection_log_connection_id",
                        column: x => x.connection_id,
                        principalTable: "connection_log",
                        principalColumn: "connection_log_id",
                        onDelete: ReferentialAction.Cascade);
                })
                .Annotation("Relational:Collation", "utf8mb4_bin");

            migrationBuilder.CreateTable(
                name: "admin_log",
                columns: table => new
                {
                    round_id = table.Column<int>(type: "int", nullable: false),
                    admin_log_id = table.Column<int>(type: "int", nullable: false),
                    type = table.Column<int>(type: "int", nullable: false),
                    impact = table.Column<sbyte>(type: "tinyint", nullable: false),
                    date = table.Column<DateTime>(type: "datetime(6)", nullable: false),
                    message = table.Column<string>(type: "longtext", nullable: false, collation: "utf8mb4_bin"),
                    json = table.Column<string>(type: "longtext", nullable: false, collation: "utf8mb4_bin")
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_admin_log", x => new { x.round_id, x.admin_log_id });
                    table.ForeignKey(
                        name: "FK_admin_log_round_round_id",
                        column: x => x.round_id,
                        principalTable: "round",
                        principalColumn: "round_id",
                        onDelete: ReferentialAction.Cascade);
                })
                .Annotation("Relational:Collation", "utf8mb4_bin");

            migrationBuilder.CreateTable(
                name: "admin_messages",
                columns: table => new
                {
                    admin_messages_id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("MySql:ValueGenerationStrategy", MySqlValueGenerationStrategy.IdentityColumn),
                    round_id = table.Column<int>(type: "int", nullable: true),
                    player_user_id = table.Column<Guid>(type: "char(36)", nullable: true, collation: "ascii_general_ci"),
                    playtime_at_note = table.Column<long>(type: "bigint", nullable: false),
                    message = table.Column<string>(type: "varchar(4096)", maxLength: 4096, nullable: false, collation: "utf8mb4_bin"),
                    created_by_id = table.Column<Guid>(type: "char(36)", nullable: true, collation: "ascii_general_ci"),
                    created_at = table.Column<DateTime>(type: "datetime(6)", nullable: false),
                    last_edited_by_id = table.Column<Guid>(type: "char(36)", nullable: true, collation: "ascii_general_ci"),
                    last_edited_at = table.Column<DateTime>(type: "datetime(6)", nullable: true),
                    expiration_time = table.Column<DateTime>(type: "datetime(6)", nullable: true),
                    deleted = table.Column<bool>(type: "tinyint(1)", nullable: false),
                    deleted_by_id = table.Column<Guid>(type: "char(36)", nullable: true, collation: "ascii_general_ci"),
                    deleted_at = table.Column<DateTime>(type: "datetime(6)", nullable: true),
                    seen = table.Column<bool>(type: "tinyint(1)", nullable: false),
                    dismissed = table.Column<bool>(type: "tinyint(1)", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_admin_messages", x => x.admin_messages_id);
                    table.CheckConstraint("NotDismissedAndSeen", "NOT dismissed OR seen");
                    table.ForeignKey(
                        name: "FK_admin_messages_player_created_by_id",
                        column: x => x.created_by_id,
                        principalTable: "player",
                        principalColumn: "user_id",
                        onDelete: ReferentialAction.SetNull);
                    table.ForeignKey(
                        name: "FK_admin_messages_player_deleted_by_id",
                        column: x => x.deleted_by_id,
                        principalTable: "player",
                        principalColumn: "user_id",
                        onDelete: ReferentialAction.SetNull);
                    table.ForeignKey(
                        name: "FK_admin_messages_player_last_edited_by_id",
                        column: x => x.last_edited_by_id,
                        principalTable: "player",
                        principalColumn: "user_id",
                        onDelete: ReferentialAction.SetNull);
                    table.ForeignKey(
                        name: "FK_admin_messages_player_player_user_id",
                        column: x => x.player_user_id,
                        principalTable: "player",
                        principalColumn: "user_id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_admin_messages_round_round_id",
                        column: x => x.round_id,
                        principalTable: "round",
                        principalColumn: "round_id");
                })
                .Annotation("Relational:Collation", "utf8mb4_bin");

            migrationBuilder.CreateTable(
                name: "admin_notes",
                columns: table => new
                {
                    admin_notes_id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("MySql:ValueGenerationStrategy", MySqlValueGenerationStrategy.IdentityColumn),
                    round_id = table.Column<int>(type: "int", nullable: true),
                    player_user_id = table.Column<Guid>(type: "char(36)", nullable: true, collation: "ascii_general_ci"),
                    playtime_at_note = table.Column<long>(type: "bigint", nullable: false),
                    message = table.Column<string>(type: "varchar(4096)", maxLength: 4096, nullable: false, collation: "utf8mb4_bin"),
                    severity = table.Column<int>(type: "int", nullable: false),
                    created_by_id = table.Column<Guid>(type: "char(36)", nullable: true, collation: "ascii_general_ci"),
                    created_at = table.Column<DateTime>(type: "datetime(6)", nullable: false),
                    last_edited_by_id = table.Column<Guid>(type: "char(36)", nullable: true, collation: "ascii_general_ci"),
                    last_edited_at = table.Column<DateTime>(type: "datetime(6)", nullable: false),
                    expiration_time = table.Column<DateTime>(type: "datetime(6)", nullable: true),
                    deleted = table.Column<bool>(type: "tinyint(1)", nullable: false),
                    deleted_by_id = table.Column<Guid>(type: "char(36)", nullable: true, collation: "ascii_general_ci"),
                    deleted_at = table.Column<DateTime>(type: "datetime(6)", nullable: true),
                    secret = table.Column<bool>(type: "tinyint(1)", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_admin_notes", x => x.admin_notes_id);
                    table.ForeignKey(
                        name: "FK_admin_notes_player_created_by_id",
                        column: x => x.created_by_id,
                        principalTable: "player",
                        principalColumn: "user_id",
                        onDelete: ReferentialAction.SetNull);
                    table.ForeignKey(
                        name: "FK_admin_notes_player_deleted_by_id",
                        column: x => x.deleted_by_id,
                        principalTable: "player",
                        principalColumn: "user_id",
                        onDelete: ReferentialAction.SetNull);
                    table.ForeignKey(
                        name: "FK_admin_notes_player_last_edited_by_id",
                        column: x => x.last_edited_by_id,
                        principalTable: "player",
                        principalColumn: "user_id",
                        onDelete: ReferentialAction.SetNull);
                    table.ForeignKey(
                        name: "FK_admin_notes_player_player_user_id",
                        column: x => x.player_user_id,
                        principalTable: "player",
                        principalColumn: "user_id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_admin_notes_round_round_id",
                        column: x => x.round_id,
                        principalTable: "round",
                        principalColumn: "round_id");
                })
                .Annotation("Relational:Collation", "utf8mb4_bin");

            migrationBuilder.CreateTable(
                name: "admin_watchlists",
                columns: table => new
                {
                    admin_watchlists_id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("MySql:ValueGenerationStrategy", MySqlValueGenerationStrategy.IdentityColumn),
                    round_id = table.Column<int>(type: "int", nullable: true),
                    player_user_id = table.Column<Guid>(type: "char(36)", nullable: true, collation: "ascii_general_ci"),
                    playtime_at_note = table.Column<long>(type: "bigint", nullable: false),
                    message = table.Column<string>(type: "varchar(4096)", maxLength: 4096, nullable: false, collation: "utf8mb4_bin"),
                    created_by_id = table.Column<Guid>(type: "char(36)", nullable: true, collation: "ascii_general_ci"),
                    created_at = table.Column<DateTime>(type: "datetime(6)", nullable: false),
                    last_edited_by_id = table.Column<Guid>(type: "char(36)", nullable: true, collation: "ascii_general_ci"),
                    last_edited_at = table.Column<DateTime>(type: "datetime(6)", nullable: false),
                    expiration_time = table.Column<DateTime>(type: "datetime(6)", nullable: true),
                    deleted = table.Column<bool>(type: "tinyint(1)", nullable: false),
                    deleted_by_id = table.Column<Guid>(type: "char(36)", nullable: true, collation: "ascii_general_ci"),
                    deleted_at = table.Column<DateTime>(type: "datetime(6)", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_admin_watchlists", x => x.admin_watchlists_id);
                    table.ForeignKey(
                        name: "FK_admin_watchlists_player_created_by_id",
                        column: x => x.created_by_id,
                        principalTable: "player",
                        principalColumn: "user_id",
                        onDelete: ReferentialAction.SetNull);
                    table.ForeignKey(
                        name: "FK_admin_watchlists_player_deleted_by_id",
                        column: x => x.deleted_by_id,
                        principalTable: "player",
                        principalColumn: "user_id",
                        onDelete: ReferentialAction.SetNull);
                    table.ForeignKey(
                        name: "FK_admin_watchlists_player_last_edited_by_id",
                        column: x => x.last_edited_by_id,
                        principalTable: "player",
                        principalColumn: "user_id",
                        onDelete: ReferentialAction.SetNull);
                    table.ForeignKey(
                        name: "FK_admin_watchlists_player_player_user_id",
                        column: x => x.player_user_id,
                        principalTable: "player",
                        principalColumn: "user_id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_admin_watchlists_round_round_id",
                        column: x => x.round_id,
                        principalTable: "round",
                        principalColumn: "round_id");
                })
                .Annotation("Relational:Collation", "utf8mb4_bin");

            migrationBuilder.CreateTable(
                name: "ban_round",
                columns: table => new
                {
                    ban_round_id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("MySql:ValueGenerationStrategy", MySqlValueGenerationStrategy.IdentityColumn),
                    ban_id = table.Column<int>(type: "int", nullable: false),
                    round_id = table.Column<int>(type: "int", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ban_round", x => x.ban_round_id);
                    table.ForeignKey(
                        name: "FK_ban_round_ban_ban_id",
                        column: x => x.ban_id,
                        principalTable: "ban",
                        principalColumn: "ban_id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_ban_round_round_round_id",
                        column: x => x.round_id,
                        principalTable: "round",
                        principalColumn: "round_id",
                        onDelete: ReferentialAction.Cascade);
                })
                .Annotation("Relational:Collation", "utf8mb4_bin");

            migrationBuilder.CreateTable(
                name: "custom_vote_log",
                columns: table => new
                {
                    custom_vote_log_id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("MySql:ValueGenerationStrategy", MySqlValueGenerationStrategy.IdentityColumn),
                    round_id = table.Column<int>(type: "int", nullable: false),
                    time_created = table.Column<DateTime>(type: "datetime(6)", nullable: false),
                    title = table.Column<string>(type: "longtext", nullable: false, collation: "utf8mb4_bin"),
                    initiator_id = table.Column<Guid>(type: "char(36)", nullable: true, collation: "ascii_general_ci"),
                    state = table.Column<byte>(type: "tinyint unsigned", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_custom_vote_log", x => x.custom_vote_log_id);
                    table.ForeignKey(
                        name: "FK_custom_vote_log_player_initiator_id1",
                        column: x => x.initiator_id,
                        principalTable: "player",
                        principalColumn: "user_id",
                        onDelete: ReferentialAction.SetNull);
                    table.ForeignKey(
                        name: "FK_custom_vote_log_round_round_id",
                        column: x => x.round_id,
                        principalTable: "round",
                        principalColumn: "round_id",
                        onDelete: ReferentialAction.Cascade);
                })
                .Annotation("Relational:Collation", "utf8mb4_bin");

            migrationBuilder.CreateTable(
                name: "player_round",
                columns: table => new
                {
                    players_id = table.Column<int>(type: "int", nullable: false),
                    rounds_id = table.Column<int>(type: "int", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_player_round", x => new { x.players_id, x.rounds_id });
                    table.ForeignKey(
                        name: "FK_player_round_player_players_id",
                        column: x => x.players_id,
                        principalTable: "player",
                        principalColumn: "player_id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_player_round_round_rounds_id",
                        column: x => x.rounds_id,
                        principalTable: "round",
                        principalColumn: "round_id",
                        onDelete: ReferentialAction.Cascade);
                })
                .Annotation("Relational:Collation", "utf8mb4_bin");

            migrationBuilder.CreateTable(
                name: "profile_loadout_group",
                columns: table => new
                {
                    profile_loadout_group_id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("MySql:ValueGenerationStrategy", MySqlValueGenerationStrategy.IdentityColumn),
                    profile_role_loadout_id = table.Column<int>(type: "int", nullable: false),
                    group_name = table.Column<string>(type: "longtext", nullable: false, collation: "utf8mb4_bin")
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_profile_loadout_group", x => x.profile_loadout_group_id);
                    table.ForeignKey(
                        name: "FK_profile_loadout_group_profile_role_loadout_profile_role_load~",
                        column: x => x.profile_role_loadout_id,
                        principalTable: "profile_role_loadout",
                        principalColumn: "profile_role_loadout_id",
                        onDelete: ReferentialAction.Cascade);
                })
                .Annotation("Relational:Collation", "utf8mb4_bin");

            migrationBuilder.CreateTable(
                name: "admin_log_player",
                columns: table => new
                {
                    round_id = table.Column<int>(type: "int", nullable: false),
                    log_id = table.Column<int>(type: "int", nullable: false),
                    player_user_id = table.Column<Guid>(type: "char(36)", nullable: false, collation: "ascii_general_ci")
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_admin_log_player", x => new { x.round_id, x.log_id, x.player_user_id });
                    table.ForeignKey(
                        name: "FK_admin_log_player_admin_log_round_id_log_id",
                        columns: x => new { x.round_id, x.log_id },
                        principalTable: "admin_log",
                        principalColumns: new[] { "round_id", "admin_log_id" },
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_admin_log_player_player_player_user_id",
                        column: x => x.player_user_id,
                        principalTable: "player",
                        principalColumn: "user_id",
                        onDelete: ReferentialAction.Cascade);
                })
                .Annotation("Relational:Collation", "utf8mb4_bin");

            migrationBuilder.CreateTable(
                name: "custom_vote_log_option",
                columns: table => new
                {
                    vote_id = table.Column<int>(type: "int", nullable: false),
                    option_idx = table.Column<short>(type: "smallint", nullable: false),
                    text = table.Column<string>(type: "longtext", nullable: false, collation: "utf8mb4_bin"),
                    vote_count = table.Column<int>(type: "int", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_custom_vote_log_option", x => new { x.vote_id, x.option_idx });
                    table.ForeignKey(
                        name: "FK_custom_vote_log_option_custom_vote_log_vote_id",
                        column: x => x.vote_id,
                        principalTable: "custom_vote_log",
                        principalColumn: "custom_vote_log_id",
                        onDelete: ReferentialAction.Cascade);
                })
                .Annotation("Relational:Collation", "utf8mb4_bin");

            migrationBuilder.CreateTable(
                name: "profile_loadout",
                columns: table => new
                {
                    profile_loadout_id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("MySql:ValueGenerationStrategy", MySqlValueGenerationStrategy.IdentityColumn),
                    profile_loadout_group_id = table.Column<int>(type: "int", nullable: false),
                    loadout_name = table.Column<string>(type: "longtext", nullable: false, collation: "utf8mb4_bin")
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_profile_loadout", x => x.profile_loadout_id);
                    table.ForeignKey(
                        name: "FK_profile_loadout_profile_loadout_group_profile_loadout_group_~",
                        column: x => x.profile_loadout_group_id,
                        principalTable: "profile_loadout_group",
                        principalColumn: "profile_loadout_group_id",
                        onDelete: ReferentialAction.Cascade);
                })
                .Annotation("Relational:Collation", "utf8mb4_bin");

            migrationBuilder.CreateIndex(
                name: "IX_admin_admin_rank_id",
                table: "admin",
                column: "admin_rank_id");

            migrationBuilder.CreateIndex(
                name: "IX_admin_flag_admin_id",
                table: "admin_flag",
                column: "admin_id");

            migrationBuilder.CreateIndex(
                name: "IX_admin_flag_flag_admin_id",
                table: "admin_flag",
                columns: new[] { "flag", "admin_id" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_admin_log_date",
                table: "admin_log",
                column: "date");

            migrationBuilder.CreateIndex(
                name: "IX_admin_log_type",
                table: "admin_log",
                column: "type");

            migrationBuilder.CreateIndex(
                name: "IX_admin_log_player_player_user_id",
                table: "admin_log_player",
                column: "player_user_id");

            migrationBuilder.CreateIndex(
                name: "IX_admin_messages_created_by_id",
                table: "admin_messages",
                column: "created_by_id");

            migrationBuilder.CreateIndex(
                name: "IX_admin_messages_deleted_by_id",
                table: "admin_messages",
                column: "deleted_by_id");

            migrationBuilder.CreateIndex(
                name: "IX_admin_messages_last_edited_by_id",
                table: "admin_messages",
                column: "last_edited_by_id");

            migrationBuilder.CreateIndex(
                name: "IX_admin_messages_player_user_id",
                table: "admin_messages",
                column: "player_user_id");

            migrationBuilder.CreateIndex(
                name: "IX_admin_messages_round_id",
                table: "admin_messages",
                column: "round_id");

            migrationBuilder.CreateIndex(
                name: "IX_admin_notes_created_by_id",
                table: "admin_notes",
                column: "created_by_id");

            migrationBuilder.CreateIndex(
                name: "IX_admin_notes_deleted_by_id",
                table: "admin_notes",
                column: "deleted_by_id");

            migrationBuilder.CreateIndex(
                name: "IX_admin_notes_last_edited_by_id",
                table: "admin_notes",
                column: "last_edited_by_id");

            migrationBuilder.CreateIndex(
                name: "IX_admin_notes_player_user_id",
                table: "admin_notes",
                column: "player_user_id");

            migrationBuilder.CreateIndex(
                name: "IX_admin_notes_round_id",
                table: "admin_notes",
                column: "round_id");

            migrationBuilder.CreateIndex(
                name: "IX_admin_rank_flag_admin_rank_id",
                table: "admin_rank_flag",
                column: "admin_rank_id");

            migrationBuilder.CreateIndex(
                name: "IX_admin_rank_flag_flag_admin_rank_id",
                table: "admin_rank_flag",
                columns: new[] { "flag", "admin_rank_id" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_admin_watchlists_created_by_id",
                table: "admin_watchlists",
                column: "created_by_id");

            migrationBuilder.CreateIndex(
                name: "IX_admin_watchlists_deleted_by_id",
                table: "admin_watchlists",
                column: "deleted_by_id");

            migrationBuilder.CreateIndex(
                name: "IX_admin_watchlists_last_edited_by_id",
                table: "admin_watchlists",
                column: "last_edited_by_id");

            migrationBuilder.CreateIndex(
                name: "IX_admin_watchlists_player_user_id",
                table: "admin_watchlists",
                column: "player_user_id");

            migrationBuilder.CreateIndex(
                name: "IX_admin_watchlists_round_id",
                table: "admin_watchlists",
                column: "round_id");

            migrationBuilder.CreateIndex(
                name: "IX_antag_profile_id_antag_name",
                table: "antag",
                columns: new[] { "profile_id", "antag_name" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_assigned_user_id_user_id",
                table: "assigned_user_id",
                column: "user_id",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_assigned_user_id_user_name",
                table: "assigned_user_id",
                column: "user_name",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_ban_banning_admin",
                table: "ban",
                column: "banning_admin");

            migrationBuilder.CreateIndex(
                name: "IX_ban_last_edited_by_id",
                table: "ban",
                column: "last_edited_by_id");

            migrationBuilder.CreateIndex(
                name: "IX_ban_address_ban_id",
                table: "ban_address",
                column: "ban_id");

            migrationBuilder.CreateIndex(
                name: "IX_ban_hwid_ban_id",
                table: "ban_hwid",
                column: "ban_id");

            migrationBuilder.CreateIndex(
                name: "IX_ban_player_ban_id",
                table: "ban_player",
                column: "ban_id");

            migrationBuilder.CreateIndex(
                name: "IX_ban_player_user_id_ban_id",
                table: "ban_player",
                columns: new[] { "user_id", "ban_id" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_ban_role_ban_id",
                table: "ban_role",
                column: "ban_id");

            migrationBuilder.CreateIndex(
                name: "IX_ban_role_role_type_role_id_ban_id",
                table: "ban_role",
                columns: new[] { "role_type", "role_id", "ban_id" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_ban_round_ban_id",
                table: "ban_round",
                column: "ban_id");

            migrationBuilder.CreateIndex(
                name: "IX_ban_round_round_id_ban_id",
                table: "ban_round",
                columns: new[] { "round_id", "ban_id" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_connection_log_server_id",
                table: "connection_log",
                column: "server_id");

            migrationBuilder.CreateIndex(
                name: "IX_connection_log_time",
                table: "connection_log",
                column: "time");

            migrationBuilder.CreateIndex(
                name: "IX_connection_log_user_id",
                table: "connection_log",
                column: "user_id");

            migrationBuilder.CreateIndex(
                name: "IX_custom_vote_log_initiator_id",
                table: "custom_vote_log",
                column: "initiator_id");

            migrationBuilder.CreateIndex(
                name: "IX_custom_vote_log_round_id",
                table: "custom_vote_log",
                column: "round_id");

            migrationBuilder.CreateIndex(
                name: "IX_ipintel_cache_address",
                table: "ipintel_cache",
                column: "address",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_job_high_priority_profile",
                table: "job",
                column: "high_priority_profile",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_job_profile_id",
                table: "job",
                column: "profile_id");

            migrationBuilder.CreateIndex(
                name: "IX_job_profile_id_job_name",
                table: "job",
                columns: new[] { "profile_id", "job_name" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_phylactery_vaults_user_id_class_id",
                table: "phylactery_vaults",
                columns: new[] { "user_id", "class_id" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_play_time_player_id_tracker",
                table: "play_time",
                columns: new[] { "player_id", "tracker" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_player_last_seen_user_name",
                table: "player",
                column: "last_seen_user_name");

            migrationBuilder.CreateIndex(
                name: "IX_player_user_id",
                table: "player",
                column: "user_id",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_player_round_rounds_id",
                table: "player_round",
                column: "rounds_id");

            migrationBuilder.CreateIndex(
                name: "IX_preference_user_id",
                table: "preference",
                column: "user_id",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_profile_preference_id",
                table: "profile",
                column: "preference_id");

            migrationBuilder.CreateIndex(
                name: "IX_profile_slot_preference_id",
                table: "profile",
                columns: new[] { "slot", "preference_id" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_profile_loadout_profile_loadout_group_id",
                table: "profile_loadout",
                column: "profile_loadout_group_id");

            migrationBuilder.CreateIndex(
                name: "IX_profile_loadout_group_profile_role_loadout_id",
                table: "profile_loadout_group",
                column: "profile_role_loadout_id");

            migrationBuilder.CreateIndex(
                name: "IX_profile_role_loadout_profile_id",
                table: "profile_role_loadout",
                column: "profile_id");

            migrationBuilder.CreateIndex(
                name: "IX_round_server_id",
                table: "round",
                column: "server_id");

            migrationBuilder.CreateIndex(
                name: "IX_round_start_date",
                table: "round",
                column: "start_date");

            migrationBuilder.CreateIndex(
                name: "IX_server_ban_hit_ban_id",
                table: "server_ban_hit",
                column: "ban_id");

            migrationBuilder.CreateIndex(
                name: "IX_server_ban_hit_connection_id",
                table: "server_ban_hit",
                column: "connection_id");

            migrationBuilder.CreateIndex(
                name: "IX_trait_profile_id_trait_name",
                table: "trait",
                columns: new[] { "profile_id", "trait_name" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_unban_ban_id",
                table: "unban",
                column: "ban_id",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_uploaded_resource_log_date",
                table: "uploaded_resource_log",
                column: "date");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "admin_flag");

            migrationBuilder.DropTable(
                name: "admin_log_player");

            migrationBuilder.DropTable(
                name: "admin_messages");

            migrationBuilder.DropTable(
                name: "admin_notes");

            migrationBuilder.DropTable(
                name: "admin_rank_flag");

            migrationBuilder.DropTable(
                name: "admin_watchlists");

            migrationBuilder.DropTable(
                name: "antag");

            migrationBuilder.DropTable(
                name: "assigned_user_id");

            migrationBuilder.DropTable(
                name: "ban_address");

            migrationBuilder.DropTable(
                name: "ban_hwid");

            migrationBuilder.DropTable(
                name: "ban_player");

            migrationBuilder.DropTable(
                name: "ban_role");

            migrationBuilder.DropTable(
                name: "ban_round");

            migrationBuilder.DropTable(
                name: "ban_template");

            migrationBuilder.DropTable(
                name: "blacklist");

            migrationBuilder.DropTable(
                name: "custom_vote_log_option");

            migrationBuilder.DropTable(
                name: "ipintel_cache");

            migrationBuilder.DropTable(
                name: "job");

            migrationBuilder.DropTable(
                name: "phylactery_vaults");

            migrationBuilder.DropTable(
                name: "play_time");

            migrationBuilder.DropTable(
                name: "player_round");

            migrationBuilder.DropTable(
                name: "profile_loadout");

            migrationBuilder.DropTable(
                name: "role_whitelists");

            migrationBuilder.DropTable(
                name: "server_ban_exemption");

            migrationBuilder.DropTable(
                name: "server_ban_hit");

            migrationBuilder.DropTable(
                name: "trait");

            migrationBuilder.DropTable(
                name: "unban");

            migrationBuilder.DropTable(
                name: "uploaded_resource_log");

            migrationBuilder.DropTable(
                name: "whitelist");

            migrationBuilder.DropTable(
                name: "admin");

            migrationBuilder.DropTable(
                name: "admin_log");

            migrationBuilder.DropTable(
                name: "custom_vote_log");

            migrationBuilder.DropTable(
                name: "profile_loadout_group");

            migrationBuilder.DropTable(
                name: "connection_log");

            migrationBuilder.DropTable(
                name: "ban");

            migrationBuilder.DropTable(
                name: "admin_rank");

            migrationBuilder.DropTable(
                name: "round");

            migrationBuilder.DropTable(
                name: "profile_role_loadout");

            migrationBuilder.DropTable(
                name: "player");

            migrationBuilder.DropTable(
                name: "server");

            migrationBuilder.DropTable(
                name: "profile");

            migrationBuilder.DropTable(
                name: "preference");
        }
    }
}
