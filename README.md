# Campus Events Management System (CEMS)

Aplicación ASP.NET Core MVC/Razor renderizada en el servidor, con ASP.NET Core Identity, EF Core, SQLite, CSS propio del proyecto y un proyecto de pruebas xUnit (relacionales y HTTP autenticadas).

## Estructura del repositorio

- `CampusEvents.sln`: solución con los dos proyectos (aplicación y pruebas)
- `CampusEvents.csproj`: aplicación MVC (en la raíz del repositorio)
- `CampusEvents.Tests/`: pruebas relacionales (SQLite aislado por prueba) y HTTP autenticadas (`WebApplicationFactory`)
- `Migrations/`: historial de migraciones de EF Core (autoridad del esquema)
- `RTM.md`: matriz de trazabilidad de requisitos (RTM) consolidada, con el estado final de cada requisito
- `docs/Project1-Traceability.md`: evidencia detallada de requisitos y aceptación (SRS v1.4.0), Lecciones 9 y 10
- `docs/SRS-Traceability.md`: historial de evidencia lección por lección (Lecciones 5–8)
- `docs/Production-Readiness.md`: registro de controles operativos (OPS-*), inventario de configuración, autoridades, datos
- `docs/Operations-SOP.md`: procedimiento de despliegue (aprobar → preflight → cambio → verificar → responder)
- `docs/Recovery-and-Incident-Response.md`: runbook de caída/restauración y playbook de incidente de Administrator
- `docs/Lesson09-Exercises.md`: ejercicios de la Lección 9 (regresión de autorización, presupuesto de peticiones, evidencia sin roster, tabletop)
- `.github/workflows/cems-ci.yml`: flujo de GitHub Actions (ver "CI" abajo); `docs/ci/cems-ci.yml` es una copia de referencia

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

## Clonar, restaurar, compilar y probar

```powershell
git clone https://github.com/Jannexiel/CampusEvents.git
cd CampusEvents
dotnet restore CampusEvents.sln
dotnet build CampusEvents.sln
dotnet test CampusEvents.sln
```

Como en la raíz hay una solución (`CampusEvents.sln`) y un proyecto (`CampusEvents.csproj`), indica siempre la solución en `restore`, `build` y `test`; sin argumento, `dotnet` no sabe cuál usar. Resultado esperado: 119 pruebas aprobadas y 8 omitidas (las de SQL Server, que solo corren si se define `CEMS_TEST_SQLSERVER`; en CI corren sobre LocalDB y pasan las 127).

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
dotnet test CampusEvents.sln --list-tests
dotnet test CampusEvents.sln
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

`artifacts/` está ignorado por git. Registrar commit, SHA-256 y resultados de pruebas en `docs/Operations-SOP.md`. El host aprobado debe aportar `ConnectionStrings__DefaultConnection`, `ASPNETCORE_ENVIRONMENT=Production` y `Application__TimeZoneId` por su configuración protegida (nunca en el repositorio). El despliegue en Azure de la Lección 10 se describe en la sección siguiente.

## Azure SQL y despliegue en Azure (Lección 10)

La app tiene dos proveedores de base de datos, elegidos con `Database__Provider`:

- `Sqlite` (por defecto): Development y la mayoría de las pruebas.
- `SqlServer`: producción en Azure SQL. Tiene su propio historial de migraciones en `Migrations/SqlServer` (contexto `SqlServerMigrationsDbContext`).

```powershell
# Migraciones de SQL Server (las aplica el operador con la identidad de administración, nunca la app)
$env:ConnectionStrings__DefaultConnection = "<conexión de administración, fuera de Git>"
dotnet ef database update --context SqlServerMigrationsDbContext
Remove-Item Env:ConnectionStrings__DefaultConnection

# Administrador de producción (idempotente; no es un endpoint HTTP)
dotnet CampusEvents.dll bootstrap-admin   # con Bootstrap__AdminEmail y Bootstrap__AdminPassword en el entorno
```

Pruebas contra SQL Server: definir `CEMS_TEST_SQLSERVER` con una conexión a un servidor desechable (LocalDB en CI). Sin esa variable, las 8 pruebas de SQL Server se omiten.

**Entorno desplegado:** <https://cems-jannexiel.azurewebsites.net> (Windows App Service F1 + Azure SQL, oferta gratis).

- **Configuración del host:** `ASPNETCORE_ENVIRONMENT=Production`, `Database__Provider=SqlServer`, `Application__TimeZoneId`, `ConnectionStrings__DefaultConnection` (usuario `cems_runtime`, solo lectura y escritura de datos). Todo vive en la configuración de App Service, nunca en el repositorio.
- **Despliegue manual:** `az webapp deploy --type zip` con el ZIP probado. Se registran el commit y el SHA-256.
- **Despliegue híbrido:** `.github/workflows/cems-deploy-azure.yml`. Al hacer merge a `main` corre primero `cems-ci.yml`; solo si pasa, inicia sesión en Azure por OIDC (identidad `id-cems-github`, rol Website Contributor sobre la Web App) y despliega ese mismo ZIP (variables `AZURE_WEBAPP_NAME` y `AZURE_RESOURCE_GROUP`). No hay secretos de cliente ni perfiles de publicación. Primera ejecución correcta: CEMS Azure Deploy #2 (commit `c15886e`).
- **Evidencia y procedimientos:** `docs/Project1-Traceability.md` (sección Lección 10), `docs/Operations-SOP.md`, `docs/Production-Readiness.md` §10, `docs/Lesson10-Exercises.md`.

## CI (GitHub Actions)

El flujo está en `.github/workflows/cems-ci.yml`: restaura, compila en Release, ejecuta todas las pruebas, publica, empaqueta `cems-release.zip` y registra su SHA-256. Se dispara en pull requests a `main`, manualmente y como primer paso del despliegue a Azure (`cems-deploy-azure.yml`). Desde la Lección 10 también ejecuta las pruebas de SQL Server sobre LocalDB (127 en total) y guarda `cems-release.sha256`. La URL de cada ejecución, el commit y el SHA-256 se registran en `docs/Operations-SOP.md`.

Enlaces operativos: [Production-Readiness](docs/Production-Readiness.md) · [Operations-SOP](docs/Operations-SOP.md) · [Recovery-and-Incident-Response](docs/Recovery-and-Incident-Response.md)

## Rutas principales

- `/Events` — catálogo público (`search`, `categoryId`, `page`, `pageSize` = 10, 25 o 50; otro valor explícito → HTTP 400)
- `/Events/Details/{id}` — ficha (Published o Cancelled por enlace directo; Draft o inexistente → 404)
- `/Registrations/Mine` — inscripciones propias; Register/Cancel por POST
- `/Events/Manage`, `/Events/Registrations/{id}` — Organizer (roster solo del dueño, o Organizer+Administrator)
- `/Admin`, `/Admin/Events`, `/AdminUsers`, `/AdminCategories` — Administrator
- `/Account/Register`, `/Account/Login` — cuentas (Logout es POST)
