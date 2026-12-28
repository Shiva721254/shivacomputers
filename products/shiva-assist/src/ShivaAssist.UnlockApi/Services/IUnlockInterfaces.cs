using ShivaAssist.UnlockApi.Models;

namespace ShivaAssist.UnlockApi.Services;

public interface IMollieClient
{
    Task<MolliePaymentInfo> CreateIdealPaymentAsync(MolliePaymentRequest request, CancellationToken ct);

    Task<MolliePaymentInfo> GetPaymentAsync(string paymentId, CancellationToken ct);
}

public interface IUnlockOrderStore
{
    void Save(UnlockOrder order);

    UnlockOrder? FindByOrderId(string orderId);

    UnlockOrder? FindByPaymentId(string paymentId);
}
