# DevSpeak

Practica inglés técnico en voz alta: 60 lecturas de B2 a C1, puntuación palabra por palabra,
significados al instante y repaso de las palabras falladas.

**Versión web:** https://devspeak-ingles.web.app (usa Chrome o Edge y entra con Google)

## Partes del proyecto

| Carpeta | Qué es |
| --- | --- |
| `src/InglesMaster.Core` | Lecturas, puntuación, calendario y repaso (lo usan las dos apps) |
| `src/InglesMaster.Web` | La versión web (Blazor) |
| `src/InglesMaster.App` | La app de Windows (voz local, sin internet) |
| `tests` | Pruebas |

## Publicar un cambio en la web

Hace falta .NET y la herramienta `firebase` con la sesión iniciada.

```powershell
dotnet test tests/InglesMaster.Tests
```

```powershell
Remove-Item publish -Recurse -Force -ErrorAction SilentlyContinue; dotnet publish src/InglesMaster.Web -c Release -o publish
```

```powershell
firebase deploy --only "hosting,firestore"
```

## Datos y privacidad

- El progreso se guarda en Firestore; las reglas (`firestore.rules`) solo dejan que cada estudiante vea el suyo.
- Al grabar, el navegador envía el audio a su propio servicio de voz (Google o Microsoft).
- No hay claves en el repositorio: la web pide su configuración a Firebase Hosting al abrirse.
