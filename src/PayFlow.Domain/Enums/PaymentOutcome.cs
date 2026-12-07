namespace PayFlow.Domain.Enums;

public enum PaymentOutcome
{
    Paid = 0,
    Underpaid = 1,
    Overpaid = 2,
    AlreadyPaid = 3,
    Expired = 4,
    InvalidAmount = 5
}
