# Expense Claims: one-page design

**Product slice.** An employee submits an expense claim, a manager approves or rejects it, and finance marks the approved claims as paid. The employee gets an email at each result.

**Shape.** Modular monolith: one API, one deployment, one database. Each module has its own SQL schema and never reads another module's tables. Microservices would add several deployments and network calls, which one developer and one small product don't need.

## Bounded contexts

| Context (module) | What it owns | What "claim" means here |
|---|---|---|
| **Claims** (core) | Claims, expense items, the decision | A request that moves from draft to a decision |
| **Payments** | One payment for each approved claim | An amount to pay to an employee |
| **Notifications** | Emails that were sent | Something to tell a person about |

Login and roles (Employee, Manager, Finance) come from Entra ID. It is outside the product, so it is not a module.

## Core aggregate: `ExpenseClaim`

`ExpenseClaim` is the root. `ExpenseItem` (description, amount, date) can only be changed through it.

States: `Draft -> Submitted -> Approved` or `Rejected`

Rules it protects:
1. Items can be added or removed only while the claim is a draft.
2. A claim needs at least one item, and every amount must be above zero.
3. Only the employee who owns the claim can submit it.
4. Only a submitted claim can be approved or rejected, and only once.
5. Any user with the Manager role can approve or reject a claim, but never their own.
6. A rejection needs a reason.

The total is calculated from the items. All amounts are in INR.

## Payment

`Payment` has two states: `Pending -> Paid`. Finance pays outside the system and then marks the payment as paid by hand, only once. There is no payment gateway.

One claim can have only one payment: `ClaimId` has a unique constraint in the Payments table.

## Async flows

| Event | Published by | Who handles it |
|---|---|---|
| `ClaimSubmitted` | Claims | Notifications: email the managers' shared address |
| `ClaimApproved` | Claims | Payments: create a pending payment. Notifications: email the employee |
| `ClaimRejected` | Claims | Notifications: email the employee with the reason |
| `PaymentMade` | Payments | Notifications: email the employee |

Path of every event: the change and an outbox row are saved in one transaction -> a background relay publishes to an Azure Service Bus topic -> each module has its own subscription. Handlers save the message id, so a repeated message is skipped. If a second `ClaimApproved` for the same claim still gets through, the unique constraint on `ClaimId` blocks a second payment, and the handler treats the message as already done. After 3 failed tries a message goes to the dead-letter queue.

The approval itself is synchronous, so the manager sees the result at once. Payment creation and emails happen a little later.

## Out of scope

Payment gateway, receipt uploads, assigned managers or several approval levels, reimbursement policies and limits, other currencies, and editing a rejected claim (the employee creates a new one).

## Solution layout

```
ExpenseClaims.slnx
src/
  Api/                          starts the app, endpoints, connects the modules
  Modules/
    Claims/
      Claims.Domain             ExpenseClaim and its rules
      Claims.Application        use cases, interfaces
      Claims.Infrastructure     EF Core, outbox
      Claims.Contracts          events other modules may see
    Payments/
      Payments.Domain
      Payments.Application
      Payments.Infrastructure
      Payments.Contracts
    Notifications/
      Notifications             one project: it has no business rules
```

References point inward: Infrastructure -> Application -> Domain. A module may use another module only through its `Contracts` project.
