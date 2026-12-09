# Campus Events Management System (CEMS)

Aplicación ASP.NET Core MVC/Razor renderizada en el servidor, con ASP.NET Core Identity, EF Core, SQLite, CSS propio del proyecto y un proyecto de pruebas xUnit (relacionales y HTTP autenticadas).

## Estructura del repositorio

- `CampusEvents.csproj`: aplicación MVC (en la raíz del repositorio; no hay archivo `.slnx`)
- `CampusEvents.Tests/`: pruebas relacionales (SQLite aislado por prueba) y HTTP autenticadas (`WebApplicationFactory`)
- `Migrations/`: historial de migraciones de EF Core (autoridad del esquema)
- `docs/Project1-Traceability.md`: registro final de requisitos y aceptación (SRS v1.4.0)
- `docs/SRS-Traceability.md`: historial de evidencia lección por lección (Lecciones 5–8)
- `docs/Production-Readiness.md`: registro de controles operativos (OPS-*), inventario de configuración, autoridades, datos
- `docs/Operations-SOP.md`: procedimiento de despliegue (aprobar → preflight → cambio → verificar → responder)
- `docs/Recovery-and-Incident-Response.md`: runbook de caída/restauración y playbook de incidente de Administrator
- `docs/Lesson09-Exercises.md`: ejercicios de la Lección 9 (regresión de autorización, presupuesto de peticiones, evidencia sin roster, tabletop)
- `docs/ci/cems-ci.yml`: flujo de GitHub Actions (ver "CI" abajo)

## Requisitos previos (observados en la máquina de desarrollo, 2026-12-08)

| Componente | Versión |
| --- | --- |
| .NET SDK (`dotnet --version`) | 11.0.100 |
| Runtime necesario | Microsoft.NETCore.App / Microsoft.AspNetCore.App **10.0.x** (el proyecto apunta a `net10.0`) |
| `TargetFramework` | `net10.0` |
| EF Core (paquetes) | 10.0.15 (`Microsoft.EntityFrameworkCore.Sqlite`, `.Design`, `Identity.EntityFrameworkCore`) |
| Herramienta EF (`dotnet ef --version`, manifiesto local) | 10.0.2 (`dotnet tool restore`) |
| Base de datos | SQLite (archivo `CampusEvents.db`, ignorado por git); no se requiere SQL Server |

> Diferencia con la lección: el curso usa SQL Server/LocalDB, `src/Cems` y `net11.0`. Este repositorio usa SQLite (permitido desde la Lección 2), el proyecto en la raíz y `net10.0`. Las adaptaciones están anotadas en `docs/Project1-Traceability.md`.

## Configuración de Development (User Secrets)

Desde la raíz del repositorio (donde está `CampusEvents.csproj`):

```powershell
dotnet user-secrets set "ConnectionStrings:DefaultConnection" "Data Source=CampusEvents.db"
dotnet user-secrets set "SeedAccounts:Administrator:Email" "admin@campus.local"
dotnet user-secrets set "SeedAccounts:Administrator:Password" "<contraseña local>"
dotnet user-secrets set "SeedAccounts:Organizer:Email" "organizer@campus.local"
dotnet user-secrets set "SeedAccounts:Organizer:Password" "<contraseña local>"
```

Las contraseñas necesitan al menos 8 caracteres con mayúscula, minúscula y dígito. Ningún archivo versionado contiene credenciales; `appsettings.json` no tiene cadena de conexión.

Opcional: `Application:TimeZoneId` (zona horaria de la aplicación). En Development, si falta, se usa la zona de la máquina; **en Production es obligatoria** y la app no arranca sin ella (ver `docs/Production-Readiness.md`, política de tiempo pendiente de aprobación).

## Base de datos y aplicación

```powershell
dotnet tool restore
dotnet ef migrations list -- --environment Development
dotnet ef database update -- --environment Development
dotnet run --launch-profile https
```

Migraciones: `InitialCemsCatalog`, `AddIdentityAuthentication`, `AddParticipantRegistrations`, `EnforceCategoryNameUniqueness`. En Development, al iniciar se cargan categorías, eventos de ejemplo y las cuentas/roles `Administrator` y `Organizer` (idempotente). Nunca usar `EnsureCreated` ni recrear una base de datos con datos.

## Pruebas automáticas

```powershell
dotnet test .\CampusEvents.Tests\CampusEvents.Tests.csproj --list-tests
dotnet test .\CampusEvents.Tests\CampusEvents.Tests.csproj
```

Cada prueba crea un archivo SQLite con nombre GUID en `%TEMP%`, aplica las migraciones reales y lo borra al terminar; nunca apuntan a `CampusEvents.db`. Reloj fijo: 2026-04-15 16:00 UTC en una zona UTC−04.

Verificación de la última plaza (dos procedimientos):
1. Automático: `CompetingRequests_ForLastSeat_OnlyOnePersists` y `RegisterAndCapacityEdit_CompetingPostsPreserveInvariant`.
2. Observación de bloqueo con dos sesiones (Lección 7): una conexión SQLite toma `BEGIN IMMEDIATE`, un POST de Register espera hasta el `COMMIT` (evidencia en `docs/SRS-Traceability.md`).

## Roles, errores y calidad

- Participant: cualquier cuenta registrada. Organizer y Administrator se asignan por flujos protegidos (Organizer desde `/AdminUsers`; Administrator solo por la siembra de Development o por la autoridad de identidad).
- Todas las acciones protegidas aplican autorización en el servidor y antifalsificación en cada POST.
- Fuera de Development, los fallos inesperados muestran la página genérica `Views/Shared/Error.cshtml` (HTTP 500, sin detalles técnicos, con una referencia de correlación).
- Login y Register (POST) tienen un presupuesto de peticiones (laboratorio: 5 por minuto por ruta y dirección); el exceso recibe HTTP 429 con `Retry-After`.
- Registro HTTP solo de metadatos (método, ruta, estado, duración) en la categoría `Microsoft.AspNetCore.HttpLogging.HttpLoggingMiddleware`.
- Navegadores verificados: ver `docs/Project1-Traceability.md` (NFR-COM).

## Publicación (Release) y despliegue

```powershell
dotnet publish .\CampusEvents.csproj -c Release -o .\artifacts\CampusEvents-Release
tar -cf .\artifacts\CampusEvents-Release.tar -C .\artifacts\CampusEvents-Release .
certutil -hashfile .\artifacts\CampusEvents-Release.tar SHA256
```

`artifacts/` está ignorado por git. Registrar commit, SHA-256 y resultados de pruebas en `docs/Operations-SOP.md`. El host aprobado debe aportar `ConnectionStrings__DefaultConnection`, `ASPNETCORE_ENVIRONMENT=Production` y `Application__TimeZoneId` por su configuración protegida (nunca en el repositorio). El despliegue, la migración y la verificación en vivo se hacen en la Lección 10.

## CI (GitHub Actions)

El flujo está en `docs/ci/cems-ci.yml` y debe vivir en `.github/workflows/cems-ci.yml`: restaura, compila en Release, ejecuta todas las pruebas, publica, empaqueta `cems-release.zip` y registra su SHA-256. Se dispara en pull requests a `main` y manualmente. Para activarlo, copiar el archivo a `.github/workflows/cems-ci.yml`, hacer commit en una rama y abrir un pull request a `main`; registrar la URL de la ejecución, el commit y el SHA-256 en `docs/Operations-SOP.md`.

Enlaces operativos: [Production-Readiness](docs/Production-Readiness.md) · [Operations-SOP](docs/Operations-SOP.md) · [Recovery-and-Incident-Response](docs/Recovery-and-Incident-Response.md)

## Rutas principales

- `/Events` — catálogo público (`search`, `categoryId`, `page`, `pageSize` = 10, 25 o 50; otro valor explícito → HTTP 400)
- `/Events/Details/{id}` — ficha (Published o Cancelled por enlace directo; Draft o inexistente → 404)
- `/Registrations/Mine` — inscripciones propias; Register/Cancel por POST
- `/Events/Manage`, `/Events/Registrations/{id}` — Organizer (roster solo del dueño, o Organizer+Administrator)
- `/Admin`, `/Admin/Events`, `/AdminUsers`, `/AdminCategories` — Administrator
- `/Account/Register`, `/Account/Login` — cuentas (Logout es POST)
