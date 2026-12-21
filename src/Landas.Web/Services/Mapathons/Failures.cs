namespace Landas.Web.Services.Mapathons;

/// <summary>Passes a failed result on as another kind of result, keeping the message and the field it belongs to.</summary>
internal static class Failures
{
    public static ServiceResult<T> Forward<T>(ServiceResult failed) =>
        failed.FieldErrors.Count > 0
            ? ServiceResult<T>.Invalid(failed.FieldErrors.Keys.First(), failed.MessageKey!)
            : ServiceResult<T>.Fail(failed.Error, failed.MessageKey!);

    public static ServiceResult Forward(ServiceResult failed) =>
        failed.FieldErrors.Count > 0
            ? ServiceResult.Invalid(failed.FieldErrors.Keys.First(), failed.MessageKey!)
            : ServiceResult.Fail(failed.Error, failed.MessageKey!);
}
