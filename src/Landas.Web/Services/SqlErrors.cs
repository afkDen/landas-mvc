using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;

namespace Landas.Web.Services;

/// <summary>Tells expected database refusals apart from real faults.</summary>
public static class SqlErrors
{
    /// <summary>A row with the same key or unique value exists already.</summary>
    public static bool IsDuplicate(DbUpdateException error) =>
        error.InnerException is SqlException { Number: 2601 or 2627 };

    /// <summary>Another table still points at the row.</summary>
    public static bool IsStillUsed(DbUpdateException error) =>
        error.InnerException is SqlException { Number: 547 };

    /// <summary>Two transactions waited for each other and this one was stopped. EF Core may wrap the error.</summary>
    public static bool IsDeadlock(Exception? error) =>
        error is not null && (error is SqlException { Number: 1205 } || IsDeadlock(error.InnerException));
}
