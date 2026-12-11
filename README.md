# CampusEvents

> Estado: Lección 3 (búsqueda, filtros, paginación y view models).

Aplicación ASP.NET Core MVC (CEMS) para descubrir eventos del campus. Incluye un catálogo público respaldado por EF Core y SQLite, búsqueda, filtro por categoría, paginación y fichas de evento.

## Requisitos

- .NET 10 SDK
- Herramienta local `dotnet-ef` (`dotnet tool restore`)

## Base de datos

```powershell
dotnet ef database update -- --environment Development
```

Migración: `InitialCemsCatalog`. En Development, al iniciar se cargan categorías y eventos de ejemplo.

## Ejecutar

```powershell
dotnet run
```

## Rutas principales

- `/Events` — catálogo público de eventos futuros publicados (`search`, `categoryId`, `page`, `pageSize` = 10, 25 o 50; otro valor explícito devuelve HTTP 400)
- `/Events/Details/{id}` — ficha de evento; un id inexistente o no publicado devuelve HTTP 404
