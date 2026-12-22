namespace Umbraco.Headless.Models.News;

public enum NewsOperationStatus
{
    Success,
    NotFound,
    InvalidParent,
    ValidationFailed,
    MediaNotFound,
    SaveFailed,
    PublishFailed,
    Cancelled,
}
