using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ElectronNet.Migrations
{
    /// <inheritdoc />
    public partial class AddSelfHostedServer : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<long>(
                name: "snapshot_seq",
                table: "sync_control",
                type: "INTEGER",
                nullable: false,
                defaultValue: 0L,
                comment: "最近一份快照的最后一个段序号");

            migrationBuilder.AddColumn<string>(
                name: "sync_uid",
                table: "rich_presence_record",
                type: "TEXT",
                maxLength: 32,
                nullable: true,
                comment: "多设备同步 ID");

            migrationBuilder.AddColumn<string>(
                name: "sync_uid",
                table: "presence_group_record",
                type: "TEXT",
                maxLength: 32,
                nullable: true,
                comment: "多设备同步 ID");

            migrationBuilder.AddColumn<string>(
                name: "sync_uid",
                table: "friend_status_record",
                type: "TEXT",
                maxLength: 32,
                nullable: true,
                comment: "多设备同步 ID");

            migrationBuilder.AddColumn<string>(
                name: "sync_uid",
                table: "friend_observation_window",
                type: "TEXT",
                maxLength: 32,
                nullable: true,
                comment: "多设备同步 ID");

            migrationBuilder.AddColumn<string>(
                name: "sync_uid",
                table: "friend_achievement_progress",
                type: "TEXT",
                maxLength: 32,
                nullable: true,
                comment: "多设备同步 ID");

            migrationBuilder.CreateIndex(
                name: "rich_presence_record_sync_uid_uidx",
                table: "rich_presence_record",
                column: "sync_uid",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "presence_group_record_sync_uid_uidx",
                table: "presence_group_record",
                column: "sync_uid",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "friend_status_record_sync_uid_uidx",
                table: "friend_status_record",
                column: "sync_uid",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "friend_observation_window_sync_uid_uidx",
                table: "friend_observation_window",
                column: "sync_uid",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "friend_achievement_progress_sync_uid_uidx",
                table: "friend_achievement_progress",
                column: "sync_uid",
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "rich_presence_record_sync_uid_uidx",
                table: "rich_presence_record");

            migrationBuilder.DropIndex(
                name: "presence_group_record_sync_uid_uidx",
                table: "presence_group_record");

            migrationBuilder.DropIndex(
                name: "friend_status_record_sync_uid_uidx",
                table: "friend_status_record");

            migrationBuilder.DropIndex(
                name: "friend_observation_window_sync_uid_uidx",
                table: "friend_observation_window");

            migrationBuilder.DropIndex(
                name: "friend_achievement_progress_sync_uid_uidx",
                table: "friend_achievement_progress");

            migrationBuilder.DropColumn(
                name: "snapshot_seq",
                table: "sync_control");

            migrationBuilder.DropColumn(
                name: "sync_uid",
                table: "rich_presence_record");

            migrationBuilder.DropColumn(
                name: "sync_uid",
                table: "presence_group_record");

            migrationBuilder.DropColumn(
                name: "sync_uid",
                table: "friend_status_record");

            migrationBuilder.DropColumn(
                name: "sync_uid",
                table: "friend_observation_window");

            migrationBuilder.DropColumn(
                name: "sync_uid",
                table: "friend_achievement_progress");
        }
    }
}
