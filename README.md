# OrderingService · DDD + CQRS

[![CI](https://github.com/ekremozenn/OrderingService/actions/workflows/ci.yml/badge.svg)](https://github.com/ekremozenn/OrderingService/actions/workflows/ci.yml)
![.NET 10](https://img.shields.io/badge/.NET-10-512BD4?logo=dotnet)
![Architecture](https://img.shields.io/badge/architecture-Clean%20%2B%20DDD%20%2B%20CQRS-orange)
![Tests](https://img.shields.io/badge/tests-29-brightgreen)
[![License: MIT](https://img.shields.io/badge/License-MIT-yellow.svg)](LICENSE)

An order management service built with **Domain-Driven Design**, **CQRS** and **Clean Architecture** on ASP.NET Core 10.
It is small enough to read in one sitting, but uses the same building blocks as a production service.

It also consumes two of my own libraries:
- [**TurkishValidators**](https://github.com/ekremozenn/TurkishValidators) — T.C. Kimlik No and phone value objects
- [**AspNetCore.Idempotency**](https://github.com/ekremozenn/AspNetCore.Idempotency) — `POST /api/orders` can be retried safely and never creates a duplicate order

## Architecture

```mermaid
flowchart LR
    Api["Ordering.Api<br/>Minimal API endpoints<br/>Idempotency, ProblemDetails"]
    App["Ordering.Application<br/>Commands / Queries<br/>Handlers, Pipeline behaviors"]
    Domain["Ordering.Domain<br/>Aggregates, Value objects<br/>Domain events"]
    Infra["Ordering.Infrastructure<br/>EF Core, Repositories<br/>Unit of Work"]

    Api --> App --> Domain
    Infra --> App
    Api -.composition root.-> Infra
```

Dependencies point inward. The domain has no dependency on EF Core, ASP.NET Core or any infrastructure.

### Request flow

```mermaid
sequenceDiagram
    participant C as Client
    participant A as API
    participant S as ISender
    participant B as Behaviors
    participant H as Handler
    participant D as Order aggregate
    participant U as Unit of Work
    participant E as Event handlers

    C->>A: POST /api/orders (Idempotency-Key)
    A->>S: PlaceOrderCommand
    S->>B: Logging → Validation
    B->>H: PlaceOrderHandler
    H->>D: Order.Place(...) enforces invariants, raises OrderPlaced
    H->>U: SaveChangesAsync (one transaction)
    U->>E: publish OrderPlaced after commit
    E-->>C: confirmation e-mail
    A-->>C: 201 Created
```

## What's inside

**Domain-Driven Design**
- `Order` and `Customer` **aggregates**; `OrderLine` is only reachable through `Order`
- **Value objects**: `Money` (amount + currency, rounding, no mixed currencies), `Address`, `NationalId`, `PhoneNumber`
- **Strongly-typed IDs** (`OrderId`, `CustomerId`) using UUID v7 (`Guid.CreateVersion7`)
- **Invariants inside the aggregate**: 1–20 products, quantity 1–100, one currency, same product merged into one line
- **State transitions**: Placed → Paid → Shipped, cancel only before shipping (refund flagged if paid)
- **Domain events** (`OrderPlaced`, `OrderPaid`, `OrderShipped`, `OrderCancelled`, `CustomerRegistered`) published after commit

**CQRS**
- Commands go through repositories and aggregates. Queries read with **no-tracking projections** straight into DTOs (`IReadDbContext`)
- A **custom ~60-line mediator** (`ISender`) instead of a third-party library
- **Pipeline behaviors**: logging and validation wrap every handler
- **Result pattern** for expected failures (not found, conflict). Exceptions only for broken rules

**API**
- RFC 7807 problem responses: `400` validation, `404` not found, `409` conflict, `422` business rule (with a machine-readable `code`)
- **Idempotency-Key** required on `POST /api/orders`, optional on the other writes
- National ID is **masked** in responses (`100******46`)

## Endpoints

| Method | Route | Description |
| --- | --- | --- |
| `POST` | `/api/customers` | Register a customer |
| `GET` | `/api/customers/{id}` | Customer details |
| `GET` | `/api/customers/{id}/orders?page=1&pageSize=20` | Customer's orders, newest first |
| `POST` | `/api/orders` | Place an order (**Idempotency-Key required**) |
| `GET` | `/api/orders/{id}` | Order with its lines |
| `POST` | `/api/orders/{id}/pay` | Mark as paid |
| `POST` | `/api/orders/{id}/ship` | Ship (`{ "trackingNumber": "..." }`) |
| `POST` | `/api/orders/{id}/cancel` | Cancel (`{ "reason": "..." }`) |

Try it with [`requests.http`](src/Ordering.Api/requests.http).

## Run

```bash
git clone --recursive https://github.com/ekremozenn/OrderingService.git
cd OrderingService
dotnet run --project src/Ordering.Api     # http://localhost:5000
dotnet test
```

> The two libraries are included as git submodules under `external/`. If you cloned without `--recursive`, run `git submodule update --init`.

## Tests

- **Domain tests (19)**: aggregate invariants, state transitions, value objects
- **API tests (10)**: full lifecycle over HTTP with `WebApplicationFactory` and in-memory SQLite, plus validation, conflicts, business rules, idempotent retries and domain-event notifications

## Design decisions & next steps

- **Why a custom mediator?** It shows how the pattern works, and avoids a dependency for a few lines of code.
- **Application references EF Core** only for `IQueryable` async operators on the read side. A stricter setup would move query handlers to Infrastructure or use Dapper.
- **Next steps**: transactional outbox for reliable integration events, EF migrations instead of `EnsureCreated`, optimistic concurrency tokens on aggregates.

## License

[MIT](LICENSE)
