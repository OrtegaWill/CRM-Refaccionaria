# IT-203 — Revisión acotada (ciclo 1 de 2)

**Veredicto: PASA.** Revisado el HEAD `933cdd8b`, contra SPEC-TER-001 §14 y el servidor de `/root/wt/IT-200` (`d905f05d`). Solo lectura, sin compilar ni mutar.

## Comprobado

- **Reserva:** los 13 archivos del diff contra main están en `app/terceros/`, `nucleo/terceros/` o son la ficha.
- **Contrato contra IT-200:** multiparte `archivo`, `simular`, `huella?`, `id?`; rutas y claves del objeto coinciden; `huella` solo en cargas de simulación; la lista va sin `errores`, `advertencias` ni `totalErrores`; `POST` trae hasta 100 de cada lista y `GET /{id}` pagina ambas; el 404 mientras valida no estorba al sondeo; `importacionId` va en el cuerpo del error; `soloLectura` coincide.
- **Envío congelado:** misma clave, archivo, `simular`, `huella` e `id`. El `boundary` distinto del reintento no rompe la idempotencia (`IdempotenciaMiddleware.Resumir` lo normaliza). Hay prueba L27 (`importacion-terceros.spec.ts:294`).
- **Permisos:** entrada con `ter.tercero.importar`; enviar pide además crear y editar. Empresa y sucursal no salen de la pantalla.

## Salir con un envío sin confirmar: no es bloqueante

La importación es una vista sin ruta y navegar a otra sección la destruye, con lo que se pierden clave e `id`. No se duplica nada: aplicar es una sola transacción, `clave_externa` es única por empresa y repetir el archivo exige simular y deja filas sin cambio; la lista de cargas dice qué pasó. §14.10 no exige bloquear. Menor: el aviso «No cambies de archivo ni salgas» (`importacion-terceros.ts`, bloque `data-por-confirmar`) pide algo que la pantalla solo impide en parte (tampoco hay `beforeunload`). Conviene resolverlo al darle ruta (reservar `ter-cat/rutas.ts`).

## Menores

1. `importacion-terceros.ts`, `resolver`: si la aplicación inmediata se interrumpe y se revierte, la fila con ese `id` queda registrada (`Importaciones.cs`, alta en otra operación) y el reintento con el mismo `id` responde 422 `core.datos_invalidos` en `id` («Ya se usó»). La conclusión «no aplicado» es correcta y «Aplicar» vuelve a servir con `id` nuevo, pero el mensaje confunde y la lista no se relee. Propuesta: en ese caso leer `GET /{id}` y refrescar las cargas.
2. `reintentar` no reanuda el sondeo ni el aviso de avance.
3. `hayMasObservaciones`: con exactamente 100 advertencias ofrece una página siguiente vacía (el contrato no da total de advertencias).

## Para la revisión de IT-200 (no es de esta ficha)

El reintento interno por bloqueo mutuo del middleware vuelve a ejecutar con el mismo `id`, cuya fila ya quedó confirmada: parece que respondería «Ya se usó» en vez de reintentar. Deducido por lectura, no probado.

## No verificado

Pruebas, lint, axe y paquete (no se compiló ni se consultó la CI; la ficha declara `npm run verificar` en verde). Mutaciones: no se corrieron; las tres de la ficha quedan como declaradas. Sin prueba contra servidor real.

Limpieza: sin procesos ni contenedores propios.
