using System.Collections.Concurrent;
using ShivaAssist.UnlockApi.Models;

namespace ShivaAssist.UnlockApi.Services;

public sealed class InMemoryUnlockOrderStore : IUnlockOrderStore
{
    private readonly ConcurrentDictionary<string, UnlockOrder> byOrder = new(StringComparer.Ordinal);
    private readonly ConcurrentDictionary<string, string> paymentToOrder = new(StringComparer.Ordinal);

    public void Save(UnlockOrder order)
    {
        ArgumentNullException.ThrowIfNull(order);
        byOrder[order.OrderId] = order;
        paymentToOrder[order.PaymentId] = order.OrderId;
    }

    public UnlockOrder? FindByOrderId(string orderId) =>
        byOrder.TryGetValue(orderId, out var order) ? order : null;

    public UnlockOrder? FindByPaymentId(string paymentId) =>
        paymentToOrder.TryGetValue(paymentId, out var id) ? FindByOrderId(id) : null;
}
