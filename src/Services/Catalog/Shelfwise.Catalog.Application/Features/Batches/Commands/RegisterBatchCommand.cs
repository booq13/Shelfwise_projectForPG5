using Shelfwise.Catalog.Application.Abstractions.Messaging;
using Shelfwise.Catalog.Application.DTOs;

namespace Shelfwise.Catalog.Application.Features.Batches.Commands;

public sealed record RegisterBatchCommand(Guid ProductId, int Quantity, DateOnly ExpiryDate) : ICommand<BatchDto>;
