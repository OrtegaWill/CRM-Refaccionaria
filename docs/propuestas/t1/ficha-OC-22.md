# IT-nnn (OC-22) — Pantallas: recepción, ficha de la orden y configuración del taller; habilitadora de pantallas (borrador)

- Estado: **Borrador.** Se lanza con T1, en paralelo con OC-06 y OC-33, contra el contrato de SPEC-TAL-001 §6.1 (L5); el recorrido contra el servidor real espera a que OC-07 esté en `main`.
- Programador: uno, carril P2 (pantallas TAL). Modelo: Sonnet.
- Rama / worktree: `iter/IT-nnn-tal-pantallas-recepcion` / `/root/wt/IT-nnn`
- Clasificación: **compleja** (datos personales, firma, captura en teléfono, teclado). Sin integración .NET (no toca el servidor); pruebas de Angular filtradas a su carpeta.
- Habilitadora de pantallas de T1 (plan §5.2): toma rutas, entornos, banderas y menú, y deja la ficha de la orden con sus pestañas vacías para OC-23 a OC-27.

## Entrada
- Especificación: SPEC-TAL-001 §6.1 punto 6 (archivos y firma) y punto 8 (pantallas; tableta y teléfono); `diseno-interfaz.md` §3.4 (excepción del taller en teléfono, DEC-209 D8, SC-025) y §6 (distribución TAL).
- Historias: US-TAL-001, US-TAL-003, US-TAL-004, US-TAL-027 (listas y campos), US-TAL-031 (tableta).
- Decisiones: DEC-209 (D4, D7, D8). Pregunta 4 del cuestionario (firma): sin respuesta rige «ambas» (N3).
- Datos del negocio: ninguno; no se siembran listas ni campos.

## Objetivo
Detrás de la bandera `taller` (apagada), el asesor recibe una unidad con el asistente de ocho pasos en PC, tableta o teléfono, ve la ficha de la orden y configura listas de verificación y campos obligatorios.

## Alcance
- **Sí:**
  1. Bandera `taller`, **apagada** en `entorno.ts` y en `entorno.desarrollo.ts` (encenderla es decisión aparte); con ella apagada no hay entrada de menú, ninguna ruta `/taller/...` coincide (sigue la pantalla pendiente) y no sale ninguna petición a `/tal`.
  2. Servicio de API `bibliotecas/nucleo/taller/` (tipos, servicio, mensajes de error de los códigos `tal.*` y `BR-TAL-020` de §6.1 punto 4), un servicio por área (plan §3).
  3. **Recepción (asistente):** 1) cliente y unidad, con alta de ambos sin salir y aviso de BR-TER-004 que ofrece el cambio de propietario por la ruta de TER; 2) motivo y síntomas; 3) ficha; 4) lista (si no hay lista vigente, el paso no aparece); 5) pertenencias y daños; 6) revisar y abrir (aquí nace el folio; 409 de orden abierta pide confirmar; lectura menor pide nota); 7) fotografías (se reducen a 1600 px en JPEG y se quita la ubicación; las pendientes muestran su estado y se reintentan); 8) firma con el dedo en pantalla completa **o** archivo de la hoja firmada, o motivo; y comprobante. Borrador al cambiar de paso y cada 20 s si hubo cambios.
  4. **Ficha de la orden:** encabezado con estado y botones que salen de `acciones` (la pantalla no repite la máquina de estados); pestañas Recepción y Bitácora con contenido, y Diagnóstico, Presupuesto, Trabajo y Entrega vacías para las siguientes iteraciones.
  5. **Configuración del taller:** listas de verificación (ingreso y calidad) y campos obligatorios por tipo de unidad.
  6. Lista de órdenes mínima para llegar a la ficha (búsqueda `q`); el tablero es de OC-27.
- **No:** tablero y expediente (OC-27), citas (OC-21), diagnóstico y presupuesto (OC-23), mis trabajos, asignación, técnicos y bahías (OC-25), entrega y caja (OC-26); encender la bandera; textos legales en la firma o el comprobante.

## Archivos reservados
Crea: `src/frontend/aplicacion/src/app/taller/**`, `src/frontend/bibliotecas/nucleo/taller/**`.
Modifica: `aplicacion/src/app/{app.routes.ts, entorno.ts, entorno.desarrollo.ts, entorno.spec.ts}`, `aplicacion/src/app/cascaron/{menu.ts, secciones.ts, cascaron.spec.ts}`, `aplicacion/src/app/guardias/guardias.spec.ts`, `aplicacion/src/app/pantalla-pendiente/pantalla-pendiente.spec.ts` (las tres spec nombran `/taller` o `tal.`; tocarlas solo si fallan), `bibliotecas/nucleo/configuracion/entorno.ts` (tipo `Banderas`), `bibliotecas/nucleo/index.ts` (exportaciones), `herramientas/banderas.prueba.mjs`, y esta ficha.
Si los recorridos (`herramientas/recorrido/**/menus.mjs`) exigen la entrada nueva, se detiene y avisa: no están reservados.

## Criterios comprobables
1. Bandera apagada: sin entrada «Taller» activa en el menú, `/taller/recepcion` muestra la pantalla pendiente y ninguna petición sale a `/api/v1/tal` (spec con el interceptor de pruebas); `banderas.prueba.mjs` comprueba `taller: false` en los dos entornos.
2. Asistente: «Abrir» se habilita solo con cliente, unidad y motivo; un 422 `BR-TAL-020` marca cada campo de `detalle` en su paso; un 409 `tal.unidad.con_orden_abierta` muestra las órdenes y reenvía con `confirmarOrdenAbierta`; un 422 `tal.recepcion.lectura_menor` pide la nota y reenvía.
3. Doble toque o repetición por red en «Abrir» usa la misma `Idempotency-Key` y deja una sola orden; la respuesta repetida se muestra como éxito, no como error.
4. Borrador: se guarda al cambiar de paso y a los 20 s con cambios (reloj simulado); al volver se ofrece retomarlo; abrir la orden lo descarta.
5. Fotografías: la imagen que se sube mide 1600 px o menos por lado, es JPEG y no lleva datos de ubicación (prueba con un archivo con ubicación); sin conexión se conservan en pantalla con «Sin conexión con el servidor» y se reintentan.
6. Firma: con la recepción cambiada mientras firmaba (409 `tal.recepcion.cambio`) se pide revisar y volver a firmar; con motivo, la orden queda marcada «sin aceptación» y se ve en el encabezado.
7. Ficha: los botones son exactamente los de `acciones` de la respuesta (spec con dos respuestas distintas); bitácora paginada en orden ascendente.
8. Configuración: crear y editar una lista; el 422 `tal.lista.repetida` se muestra en el campo; quitar un punto lo deja inactivo.
9. A 1280, 768 y 390 px: recepción completa, controles de 44 px o más y una sola acción principal; en teléfono solo recepción y ficha de lectura (excepción D8).
10. Teclado completo en las tres pantallas; `violacionesAxe` sin hallazgos; estados cargando, vacío con qué hacer, error con «Reintentar» y sin permiso (la opción no aparece).
11. Sin `tal.orden.abrir` no aparece «Recibir unidad»; sin `tal.asignacion.administrar` no aparece la configuración.
12. Cerrar con algo pendiente (borrador o fotografía) pide confirmación.

## Mutaciones
No aplica DEC-110 (pantallas sin dinero ni inventario). El revisor comprueba a mano que no se manda ubicación en la imagen y que el folio no se muestra antes del paso 6.

## Pendiente antes de lanzar
Pregunta 4 del cliente (firma): sin respuesta, «ambas» (no detiene). Encender `taller` en desarrollo para el recorrido: lo decide el coordinador cuando OC-07 esté en `main`.

## Aprobación del plan
| Responsable técnico | Fecha | Decisión |
|---|---|---|
| | | |
