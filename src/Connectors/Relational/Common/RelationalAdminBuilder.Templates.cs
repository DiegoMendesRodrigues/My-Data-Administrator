using MyDataAdministrator.Domain.Databases;

namespace MyDataAdministrator.Connectors.Relational;

/// <summary>Models of new routines (ADR-MDA-093). They only write text in the editor; the terminator of each database is there.</summary>
public sealed partial class RelationalAdminBuilder
{
    /// <inheritdoc />
    public string? BuildRoutineTemplate(DatabaseObjectKind kind)
    {
        var function = kind == DatabaseObjectKind.Function;
        if (!function && kind != DatabaseObjectKind.Procedure)
        {
            return null;
        }

        return flavor switch
        {
            AdminFlavor.PostgreSql => function
                ? "CREATE FUNCTION function_name(value integer) RETURNS integer\nLANGUAGE plpgsql AS $$\nBEGIN\n    RETURN value;\nEND;\n$$;\n"
                : "CREATE PROCEDURE procedure_name(value integer)\nLANGUAGE plpgsql AS $$\nBEGIN\n    -- statements\nEND;\n$$;\n",
            AdminFlavor.SqlServer => function
                ? "CREATE FUNCTION function_name(@value int) RETURNS int\nAS\nBEGIN\n    RETURN @value;\nEND;\n"
                : "CREATE PROCEDURE procedure_name\n    @value int\nAS\nBEGIN\n    SELECT @value;\nEND;\n",
            AdminFlavor.MySql => function
                ? "DELIMITER $$\nCREATE FUNCTION function_name(value INT) RETURNS INT DETERMINISTIC\nBEGIN\n    RETURN value;\nEND$$\nDELIMITER ;\n"
                : "DELIMITER $$\nCREATE PROCEDURE procedure_name(IN value INT)\nBEGIN\n    SELECT value;\nEND$$\nDELIMITER ;\n",
            AdminFlavor.Oracle => function
                ? "CREATE OR REPLACE FUNCTION function_name(p_value NUMBER) RETURN NUMBER\nAS\nBEGIN\n    RETURN p_value;\nEND;\n/\n"
                : "CREATE OR REPLACE PROCEDURE procedure_name(p_value NUMBER)\nAS\nBEGIN\n    NULL;\nEND;\n/\n",
            AdminFlavor.Firebird => function
                ? "SET TERM ^ ;\nCREATE FUNCTION function_name(p_value INTEGER) RETURNS INTEGER\nAS\nBEGIN\n    RETURN p_value;\nEND^\nSET TERM ; ^\n"
                : "SET TERM ^ ;\nCREATE PROCEDURE procedure_name(p_value INTEGER)\nAS\nBEGIN\n    EXIT;\nEND^\nSET TERM ; ^\n",

            // The splitter keeps only a one-statement SQL PL routine whole.
            AdminFlavor.Db2 => function
                ? "CREATE FUNCTION function_name(p_value INTEGER) RETURNS INTEGER\nLANGUAGE SQL\nRETURN p_value;\n"
                : null,
            AdminFlavor.DuckDb => function ? "CREATE MACRO function_name(value) AS value + 1;\n" : null,
            _ => null,
        };
    }
}
