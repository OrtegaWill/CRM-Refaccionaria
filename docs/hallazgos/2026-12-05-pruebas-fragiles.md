# Pruebas frágiles: hora, fecha, esperas fijas y carga (5 dic 2026)

Auditoría por lectura de `main` (`f96e03d3`). No se compiló, no se ejecutó nada y no se cambió código.
Rutas relativas a `refaccionarias-platform/src/`.

## Resumen

| # | Caso | Tipo | Clasificación | Gravedad |
|---|---|---|---|---|
| F-1 | Volumen CRM mezcla la fecha real de la base con el reloj fijo de la aplicación | fecha | Defecto de la prueba | Alta |
| F-2 | Volumen CRM: meta de 500 ms con una sola medición en frío | carga | Inestabilidad probable, no demostrada | Media |
| F-3 | `app.spec.ts` y `app.superposiciones.spec.ts` esperan 50 y 20 ms una importación diferida | espera fija | Inestabilidad | Media |
| F-4 | Lector concurrente de versiones AUT: 300 ms para ver el estado nuevo | espera fija, carga | Inestabilidad | Baja |
| F-5 | Indicadores CRM: el mes se calcula dos veces con el reloj real | fin de mes | Inestabilidad (ventana de segundos) | Baja |

## Casos

### F-1. `backend/Pruebas/Integracion/Crm/VolumenDeCrmPruebas.cs:72-84`

- La aplicación usa `RelojAjustable` fijo en 2026-11-30 12:00 UTC (`Pruebas/Integracion/Core/EscenarioDeSesion.cs:145`), y las rutas y los `EXPLAIN` usan `e.Dia(...)` (líneas 91-99).
- La siembra usa `UTC_DATE()` y `UTC_TIMESTAMP(3)`, es decir, la fecha real (líneas 72, 74, 79, 83 y 84).
- Hoy, 5 de diciembre, las tareas abiertas vencen entre el 2 y el 10 de diciembre: ninguna cae en «hoy o mañana» de la aplicación (30 nov y 1 dic). Las cotizaciones abiertas tampoco. El periodo de indicadores deja fuera parte de lo sembrado.
- Efecto: la prueba no falla por esto; mide cada vez menos filas y puede aprobar en falso. El resultado depende del día en que se corre.
- Corrección mínima: sembrar con el reloj de la prueba. Sustituir `UTC_DATE()` por `'{e.Dia(0)}'` y `UTC_TIMESTAMP(3)` por el literal de `e.Reloj.Ahora`.

### F-2. `VolumenDeCrmPruebas.cs:34-42, 90 y 114`

- Corrida [47511810932](https://github.com/OrtegaWill/CRM-Refaccionaria/actions/runs/47511810932) (`cdc67f51`, a pedido): `historial 594 ms` contra 500. Las otras cuatro rutas pasaron con holgura (23 a 97 ms).
- `MedirAsync` toma una sola muestra, sin calentamiento, en una máquina compartida.
- No hay una segunda corrida del mismo commit: no se puede descartar que el historial incumpla la meta de verdad.
- Corrección mínima: una petición de calentamiento sin medir y la mediana de 5, como ya hace `VolumenDeHistorialDelClientePruebas`. Si la mediana sigue sobre 500 ms, es defecto de rendimiento. Aplicar después de F-1, que cambia las filas medidas.

### F-3. `frontend/aplicacion/src/app/app.spec.ts:61` y `app.superposiciones.spec.ts:24`

- `App` obtiene `SuperposicionServicio` con `import()` diferido (`app.ts:118`). Las pruebas suponen que llega en 50 ms y en 20 ms.
- Con el servidor cargado o la primera transformación del módulo, la importación puede tardar más; la prueba actúa antes de que `App` tenga el servicio y falla (en `app.spec.ts`, el panel no se cierra al salir).
- No apareció en las corridas fallidas consultadas.
- Corrección mínima: esperar la condición y no el tiempo: `await vi.waitFor(() => expect((f.componentInstance as any).superposicion).toBeDefined())`.

### F-4. `backend/Pruebas/Integracion/Automotriz/VersionesPruebas.cs:322-326`

- Un lector consulta en bucle; se activa la versión, se esperan 300 ms y se cancela. Después se exige haber visto el estado nuevo (`Assert.Contains(permitidas[1], vistas)`).
- Si la consulta que ya estaba en vuelo antes de activar tarda más de 300 ms, el bucle termina sin ninguna lectura posterior y falla.
- Corrección mínima: tras `await lector;`, agregar `vistas.Add(await EfectivasAsync(e));`.

### F-5. `frontend/aplicacion/src/app/crm/indicadores.spec.ts:14` y `:89`

- `MES = mesEnCurso(new Date())` se calcula al cargar el archivo; el componente lo vuelve a calcular al crearse (`indicadores.ts:125`).
- Si entre ambos pasa la medianoche local del último día del mes (en la CI, UTC), `expectOne(URL_PC)` no coincide.
- Corrección mínima: en esa prueba, `vi.useFakeTimers({ toFake: ['Date'] })` con `vi.setSystemTime(...)` fijo y la URL literal; restaurar con `vi.useRealTimers()`.

## Corridas fallidas de la CI

En las últimas 300 corridas listadas (desde las 06:04 UTC del 5 dic; 183 correctas, 108 canceladas) hay 2 fallidas, ambas lanzadas a pedido sobre `cdc67f51`. La muestra es corta y no permite medir frecuencia.

- **Volumen CRM** (47511810932): F-2.
- **Recorridos** (47511808928; no son pruebas .NET ni Angular). `cdc67f51` no incluye la corrección `652ea0df` (IT-316) y no hay una corrida posterior que la confirme:

| Falla | Clasificación | Estado según `652ea0df` |
|---|---|---|
| 15 comprobaciones de PDF con `largo=0` | Entorno: faltaba `pdftotext` | Corregido en el flujo (`.github/workflows/recorridos.yml:64-69`) |
| `crm`: preparación con 401 `core.sesion.no_valida` | Depende del tiempo: token de 15 min y recorridos más largos | Corregido (`frontend/herramientas/recorrido/recorrido.mjs:275-278, 287 y 334`) |
| Aviso de número de serie contado de inmediato | Inestabilidad por máquina lenta | Corregido (`navegador/automotriz.mjs`, espera del aviso) |
| `tienda`: 4 errores 403 en consola | Sin clasificar | El commit anuncia más detalle; falta repetir la corrida |
| `automotriz`: desborde lateral en `C6-ficha` (665 > 599) | Sin clasificar; parece defecto de pantalla | Igual |

Acción sugerida: relanzar `recorridos` y `volumen` (grupo CRM) sobre `main`.

## Revisado sin caso demostrable

- Esperas de 400 y 320 ms en pantallas para retardos de captura: son temporizadores reales más cortos programados antes, y vencen en orden.
- `Task.Delay` seguido de `Assert.False(tarea.IsCompleted)` en pruebas de bloqueo: con carga no fallan; a lo sumo dejan de probar el cruce.
- Finanzas combina `DateTimeOffset.UtcNow` (`EscenarioFinanzas.cs:51, 61, 64`) con el reloj fijo de la aplicación. Los casos de vencido revisados usan `e.Reloj.Ahora`; no se encontró una aserción que cambie con la fecha. Conviene que el valor por omisión sea el reloj de la prueba.
- Variables de entorno en pruebas de Reportes: las pruebas de integración comparten una colección de xUnit y se restauran; no se vio dependencia del orden.
- No se auditaron una por una todas las esperas cortas (5 a 30 ms) de los demás archivos `.spec.ts`.
