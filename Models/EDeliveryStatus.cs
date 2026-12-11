namespace Fakturio.Api.Models;

public enum EDeliveryStatus
{
    Queued = 0,
    Submitted = 1,
    Accepted = 2,
    Delivered = 3,
    Failed = 4,
    Cancelled = 5,
}
