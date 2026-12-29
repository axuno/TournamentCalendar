using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace TournamentCalendar.Data.Ef.Migrations
{
    /// <summary>
    /// Adopts the schema that already exists in the database (see Src\Database\SQL Server\CreateDDL_TournamentCalendar.sql).
    /// The tables are not created or dropped here, so Up and Down are empty.
    /// </summary>
    public partial class Baseline : Migration
    {
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // This migration is a baseline for the existing database schema.
        }

        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // This migration is a baseline for the existing database schema.
        }
    }
}
