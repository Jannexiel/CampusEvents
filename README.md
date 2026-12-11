# CampusEvents

Aplicación ASP.NET Core MVC (CEMS) para descubrir eventos del campus. Incluye un catálogo público respaldado por EF Core y SQLite, búsqueda, filtro por categoría, paginación, fichas de evento y cuentas con ASP.NET Core Identity.

## Requisitos

- .NET 10 SDK
- Herramienta local `dotnet-ef` (`dotnet tool restore`)

## Configuración inicial (Development)

Las cuentas de prueba se leen de User Secrets, nunca de archivos del repositorio:

```powershell
dotnet user-secrets set "SeedAccounts:Administrator:Email" "admin@campus.local"
dotnet user-secrets set "SeedAccounts:Administrator:Password" "<contraseña local>"
dotnet user-secrets set "SeedAccounts:Organizer:Email" "organizer@campus.local"
dotnet user-secrets set "SeedAccounts:Organizer:Password" "<contraseña local>"
```

Las contraseñas deben tener al menos 8 caracteres, con mayúscula, minúscula y dígito.

## Base de datos

```powershell
dotnet ef database update -- --environment Development
```

Migraciones: `InitialCemsCatalog` y `AddIdentityAuthentication`. En Development, al iniciar se cargan categorías, eventos y los roles/cuentas `Administrator` y `Organizer`.

## Ejecutar

```powershell
dotnet run
```

## Rutas principales

- `/Events` — catálogo público de eventos futuros publicados (`search`, `categoryId`, `page`, `pageSize` = 10, 25 o 50; otro valor explícito devuelve HTTP 400)
- `/Events/Details/{id}` — ficha de evento; un id inexistente o no publicado devuelve HTTP 404
- `/Account/Register`, `/Account/Login` — registro e inicio de sesión (Logout es POST)
- `/Participant` — página protegida con `[Authorize]`; sin sesión redirige al login y vuelve tras autenticarse
