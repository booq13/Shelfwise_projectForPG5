using Shelfwise.Catalog.Application.Abstractions.Messaging;
using Shelfwise.Catalog.Application.DTOs;

namespace Shelfwise.Catalog.Application.Features.Batches.Commands;

public sealed record ReserveStockCommand(Guid BatchId, Guid OrderId, int Quantity) : ICommand<BatchDto>;
