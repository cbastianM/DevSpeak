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

- El progreso de cada estudiante (puntuaciones, repaso y fecha de inicio) está en la base de datos común de GeoPractica (`geopractica-geo2-26`), en `courses/geotecnia-banco-parcial-2/devspeak/{uid}`. Las reglas (en el proyecto de GeoPractica) solo dejan que cada estudiante vea y guarde el suyo, y que el docente lea todos.
- DevSpeak también registra el tiempo de uso y las acciones en el seguimiento del portal. Para que el tiempo cuente, `devspeak` debe estar en el Catálogo del portal y `devspeak-ingles.web.app` autorizado en el inicio de sesión de ese proyecto.
- Al grabar, el navegador envía el audio a su propio servicio de voz (Google o Microsoft).
- La configuración de Firebase que aparece en `devspeak.js` es pública (la misma que el portal publica en `/hub/config.js`). La seguridad depende de las reglas, no de esa configuración.
