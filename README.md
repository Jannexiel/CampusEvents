# CampusEvents

> Estado: Lección 2 (datos relacionales y catálogo público de eventos con EF Core y SQLite).

Aplicación ASP.NET Core MVC (CEMS) para descubrir eventos del campus. Incluye un catálogo público respaldado por EF Core y SQLite y fichas de evento.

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

- `/Events` — catálogo público de eventos futuros publicados
- `/Events/Details/{id}` — ficha de evento; un id inexistente o no publicado devuelve HTTP 404
