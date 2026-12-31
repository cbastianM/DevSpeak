# DevSpeak

Practica inglés de geotecnia en voz alta: 120 lecturas de A1 a C1 sobre los temas de Geotecnia II y III
(los mismos de GeoFlix), puntuación palabra por palabra, significados al instante y repaso de las palabras
falladas.

**Versión web:** https://devspeak-ingles.web.app (usa Chrome o Edge y entra con Google)

## Plan de cada estudiante

La primera vez, la app pregunta en qué nivel está el estudiante y a cuál quiere llegar (A1, A2, B1, B2
o C1) y arma el plan solo con ese tramo. En **Calendario** puede cambiar los niveles, la fecha de inicio y
los días de estudio con **Recalcular fechas**: las lecturas que le faltan se reparten de nuevo y las
puntuaciones se conservan. (La app de Windows mantiene el plan de B2 a C1, de lunes a viernes.)

Las lecturas están en `src/InglesMaster.Core/plan-*.txt`, cada una con su tema en la línea `topic:`.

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
