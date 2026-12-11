# Zira

**A personal finance app for tracking income and expenses, setting monthly budgets, saving toward goals and getting reminded about bills, in English or Bulgarian.**

[![Build](https://github.com/KKDinev20/Zira-2.0/actions/workflows/deploy.yml/badge.svg)](https://github.com/KKDinev20/Zira-2.0/actions/workflows/deploy.yml)
[![End-to-end tests](https://github.com/KKDinev20/Zira-2.0/actions/workflows/e2e.yml/badge.svg)](https://github.com/KKDinev20/Zira-2.0/actions/workflows/e2e.yml)
![.NET 8](https://img.shields.io/badge/.NET-8.0-512BD4)
![License: MIT](https://img.shields.io/badge/license-MIT-green)

![Dashboard](documents/screenshots/dashboard.png)

## Features

- **Transactions:** record income and expenses by category and source, in any supported currency, with a quick-add form for everyday spending.
- **Budgets:** set a monthly limit per category with your own warning threshold. Spending is calculated from your transactions and converted to the budget's currency.
- **Savings goals:** track progress toward a target and set aside 10% of an income with one click (only once per income).
- **Analytics:** income vs. expenses, budget vs. actual spending, top expense categories, net worth, month-by-month comparison and savings rate.
- **Bill reminders:** real-time notifications in the app (SignalR) and a daily email digest (SendGrid), each switchable in your profile.
- **Two languages:** English and Bulgarian, switchable on every page.
- **Security:** every record is scoped to its owner, all forms are protected against CSRF, and the notification hub requires login.

## Screenshots

| Budgets | Financial overview |
|---|---|
| ![Budgets](documents/screenshots/budgets.png) | ![Financial overview](documents/screenshots/finance-overview.png) |

A full walkthrough video is in [`documents/Zira - video.mp4`](documents/Zira%20-%20video.mp4).

## Demo account

Running locally with the settings below creates a demo account with six months of sample data: transactions, budgets in every state (under, near and over the limit), savings goals and bill reminders.

| Email | Password |
|---|---|
| `e2e@zira.test` | `E2e_Only_Passw0rd!` |

## Tech stack

- **Backend:** C# 12, ASP.NET Core 8 MVC, Entity Framework Core 8, ASP.NET Core Identity, SignalR
- **Database:** SQL Server
- **Frontend:** Razor views, Bootstrap 5, ApexCharts, JavaScript
- **Email:** SendGrid
- **Testing:** xUnit, FluentAssertions, Moq, `WebApplicationFactory` integration tests, Cypress end-to-end tests
- **CI:** GitHub Actions (build, unit and integration tests, Cypress against SQL Server in a container)
- **Code quality:** StyleCop analyzers

## Architecture

The solution is split into layers, each in its own project. Each layer only depends on the layers below it.

```mermaid
flowchart TD
    P["Zira.Presentation<br/>MVC controllers, Razor views, SignalR hub"]
    S["Zira.Services<br/>business logic: transactions, budgets, analytics,<br/>currency conversion, reminders, email"]
    D["Zira.Data<br/>EF Core context, entities, migrations"]
    C["Zira.Common<br/>localized texts (resx, English and Bulgarian)"]
    DB[(SQL Server)]

    P --> S
    P --> C
    S --> D
    S --> C
    D --> DB
```
More detailed design documents are in [`documents/diagrams`](documents/diagrams):

- [Class diagram of the main projects](documents/diagrams/Class%20diagram/Main%20projects%20diagram.png)
- [Entity relationship diagram](documents/diagrams/ERD%20diagram/ERD%20Diagram.png)
- [Use case diagram](documents/diagrams/Use%20case%20diagram/Use%20case%20diagram.png)
- Activity and sequence diagrams for the main flows

## Run it locally

### Requirements

- [.NET 8 SDK](https://dotnet.microsoft.com/download/dotnet/8.0)
- SQL Server (Express or LocalDB is enough)
- Node.js 20 or later, only for the end-to-end tests

### Steps

1. **Clone the repository.**

   ```bash
   git clone https://github.com/KKDinev20/Zira-2.0.git
   cd Zira-2.0
   ```

2. **Create `src/Zira.Presentation/appsettings.Development.json`** with your connection string. The `E2E` section creates the demo account and its sample data on startup; leave it out if you don't want it.

   ```json
   {
     "ConnectionStrings": {
       "DefaultConnection": "Server=(localdb)\\MSSQLLocalDB;Database=Zira;Trusted_Connection=True;TrustServerCertificate=True;"
     },
     "SendGrid": {
       "Enabled": false,
       "EnableEmailSending": false
     },
     "E2E": {
       "SeedUserEmail": "e2e@zira.test",
       "SeedUserPassword": "E2e_Only_Passw0rd!"
     }
   }
   ```

   To send real reminder emails, set `SendGrid:Enabled` and `SendGrid:EnableEmailSending` to `true` and store your API key as a user secret:

   ```bash
   dotnet user-secrets set "SendGrid:ApiKey" "<your key>" --project src/Zira.Presentation
   ```

3. **Run the app.** The database is created and migrated on startup.

   ```bash
   dotnet run --project src/Zira.Presentation
   ```

   Open http://localhost:5148 and log in with the demo account, or register your own.

## Tests

**Unit and integration tests** (xUnit):

```bash
dotnet test
```

**End-to-end tests** (Cypress). Start the app with the demo account configured and the interface in Bulgarian, which the tests check for:

```bash
dotnet run --project src/Zira.Presentation --Localization:DefaultCulture=bg
```

Then, in a second terminal:

```bash
cd test/Zira.EndToEndTests
npm ci
cp cypress.env.example.json cypress.env.json   # fill in the demo account's email and password
npx cypress run
```

Both test suites also run on every push in GitHub Actions. The end-to-end workflow starts SQL Server in a container, migrates the database, seeds the demo account and runs Cypress against the app.

## Project structure

```
src/
  Zira.Common/         Localized texts (resx) and helpers
  Zira.Data/           Entities, EF Core context, migrations
  Zira.Services/       Business logic, one folder per feature
  Zira.Presentation/   MVC app: controllers, views, static files
test/
  Zira.Services.Tests/       Unit tests for the services
  Zira.Presentation.Tests/   Integration tests with WebApplicationFactory
  Zira.EndToEndTests/        Cypress tests
documents/             Business analysis, presentation, video, UML diagrams
```

## License

[MIT](LICENSE) © Konstantin Dinev