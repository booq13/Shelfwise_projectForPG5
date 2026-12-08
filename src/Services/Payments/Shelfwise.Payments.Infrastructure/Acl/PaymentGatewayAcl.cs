using Shelfwise.Payments.Application.Ports;
using Shelfwise.Payments.Domain.ValueObjects;

namespace Shelfwise.Payments.Infrastructure.Acl;

internal sealed class PaymentGatewayAcl : IPaymentGatewayPort
{
    private const int SuccessCode = 0;

    private readonly PaymentGatewayTranslator _translator;
    private readonly PaymentGatewayAdapter _adapter;

    public PaymentGatewayAcl(PaymentGatewayTranslator translator, PaymentGatewayAdapter adapter)
    {
        _translator = translator;
        _adapter = adapter;
    }

    public async Task<PaymentConfirmation> ChargeAsync(PaymentId paymentId, Money amount, CancellationToken ct)
    {
        var request = _translator.ToGatewayRequest(paymentId, amount);
        var response = await _adapter.SendChargeAsync(request, ct);

        return response.ResultCode == SuccessCode
            ? _translator.ToConfirmation(response)
            : throw _translator.ToException(response.ResultCode, paymentId);
    }
}
