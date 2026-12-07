namespace PayFlow.Domain.Enums;

public enum OrderStatus
{
    Pending = 0,
    Underpaid = 1,
    Paid = 2,
    Overpaid = 3,
    Expired = 4
}
