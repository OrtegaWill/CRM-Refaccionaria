# Propuesta de enmienda: H-40, verificación y recálculo de saldos (FR-INV-005, duda T7)

**Estado: PROPUESTA. Nada rige hasta que el dueño del producto la apruebe.** Fecha: 2026-12-05.
Origen: DEC-219 (H-40 A: resolver T7 y programar en E1 la consulta y el recálculo, con permiso y bitácora, sin editar
movimientos). Pendiente P-01; la siguen P-02 (servidor) y P-03 (pantalla) de `docs/cierre-e1/pendientes-para-cerrar.md`.
`EXP/` es `refaccionarias-platform/docs/`. El código se leyó en `origin/main` (`f0f9f4f5`); no se compiló ni se
corrieron pruebas. Al aprobarse se registra como decisión y solicitud de cambio (siguiente número libre) y se aplica en
el orden de `EXP/10-sdd/control-cambios.md` §3. Los números AC y CP se confirman al integrar.

## 1. Hueco y estado del código

FR-INV-005 pide «verificar que el saldo coincide con la suma de movimientos y reportar diferencias» (E1). BR-INV-002
dice que un saldo que difiere «se reconcilia, no se corrige a mano».

| En `origin/main` hoy | Dónde (`src/backend/Modulos/Inventarios/`) |
|---|---|
| La tarea diaria compara existencia, reservado y en tránsito con su origen y guarda una fila en `inv_verificacion` | `Inventarios.Aplicacion/Tareas.cs` |
| La diferencia solo se avisa en el registro del servidor | `Inventarios.Api/TareasPeriodicasDeInventarios.cs` |
| No hay ruta, caso de uso de recálculo, permiso, evento ni pantalla | — |
| `diferencias` y `detalle` se cortan en 100: con más, el total guardado es 100 | `Tareas.cs`, `CompararSaldosAsync` (`LIMIT 100`) |
| Solo se compara desde `inv_saldo`: movimientos o reservas **sin fila de saldo** no salen, ni una sucursal sin ningún saldo | `Tareas.cs`; `VerificacionDeDatos.cs` sí cuenta los faltantes, solo tras migrar o restaurar |
| La valuación a una fecha y dos consultas de reportes toman la existencia de `existencia_resultante` del último movimiento, no del saldo ni de la suma | `Consultas.cs`, `ConsultasInventarioParaReportes.cs` (ver duda V4) |
| `inv_verificacion` ya admite leer e insertar; `inv_saldo`, leer, insertar y actualizar | `Inventarios.Contratos/TablasDeInventarios.cs` |

## 2. Texto actual y texto propuesto

En `EXP/08-specifications/inventarios/SPEC-INV-001-movimientos-saldos-reservas.md`, salvo donde se indica.

### a) §3, «Criterios de aceptación»

Actual:
> AC-INV-01 a 06, 09; CP-INV-50 a 52, 54

Propuesto:
> AC-INV-01 a 06, 09, 11; CP-INV-50 a 52, 54, 77 a 89

### b) §5.1, «Verificación de saldos»

Actual:
> **Verificación de saldos** (tarea programada, §9)
> - No hay ruta para editar saldos. El resultado de `inv_verificacion` y el recálculo desde los movimientos que ejecuta
>   un administrador (§9) no tienen ruta en §6; se agregan al catálogo de API solo si la especificación aprobada las
>   pide (duda T7).

Propuesto:
> **Verificación y recálculo de saldos** (§9, FR-INV-005)
> - No hay ruta para editar saldos. El recálculo no recibe cantidades: las obtiene del origen (BR-INV-002) y nunca
>   inserta, edita ni borra un movimiento, una reserva o un traspaso (BR-INV-001).
> - **Qué se compara**, por producto y almacén de la sucursal de la sesión: `existencia` contra la suma de
>   `sentido × cantidad` de los movimientos; `reservado` contra lo pendiente de las reservas `activa`; `enTransito`
>   contra lo enviado hacia ese almacén menos lo recibido, dañado y liberado de sus traspasos. Un par con suma distinta
>   de cero y sin fila de saldo también es una diferencia.
> - **Resultado guardado:** `diferencias` es el total real; `detalle` guarda como máximo 100. La tarea diaria recorre
>   toda sucursal con saldos o con movimientos.
> - **`GET /inv/verificaciones/ultima`** (`inv.existencia.consultar`): 200 `{ verificacion, datos }`. `verificacion`:
>   `{ id, iniciadaEn, terminadaEn, saldosRevisados, diferencias }`, o `null` si la sucursal nunca se ha verificado
>   (entonces `datos` va vacío). Cada elemento: `{ conceptoId, codigo, nombre, almacenId, almacenNombre,
>   detectado: { existencia, sumaDeMovimientos, reservado, sumaDeReservas, enTransito, sumaDeTransito },
>   vigente: { …mismos campos… }, persiste }`. `vigente` se calcula al consultar; `persiste` es falso si ese par ya
>   coincide. Sin costos.
> - **`POST /inv/verificaciones`** (`inv.saldo.recalcular`): sin cuerpo; verifica ahora la sucursal de la sesión,
>   guarda la fila y responde 201 con el objeto de la consulta anterior. No cambia ningún saldo.
> - **`POST /inv/verificaciones/recalcular`** (`inv.saldo.recalcular`): `{ lineas: [ { conceptoId, almacenId } ],
>   motivo }`; de 1 a 100 líneas sin repetir; `motivo` obligatorio, hasta 200 caracteres. En una sola transacción:
>   bloquea las filas de saldo en el orden de §7, **vuelve a sumar con el bloqueo tomado** y deja `existencia`,
>   `reservado`, `enTransito` y `ultimoMovimientoId` (el último por secuencia) iguales al origen. Crea la fila de saldo
>   si falta. Funciona también en un almacén desactivado. No toca el costo promedio, los negativos pendientes ni los
>   documentos.
> - **Respuesta:** 200 `{ lineas: [ { conceptoId, codigo, nombre, almacenId, recalculado, antes, despues,
>   disponibleNegativo } ] }`; `antes` y `despues` son `{ existencia, reservado, enTransito }`. Una línea que ya
>   coincidía responde `recalculado: false` y no escribe nada, ni bitácora ni evento.
> - **Idempotencia:** los dos `POST` aceptan `Idempotency-Key` con las reglas de §5.1.
> - **Errores** (todo o nada): 422 `core.datos_invalidos` (líneas o motivo); 404 `core.no_existe` (producto, almacén o
>   par sin saldo ni origen, o de otra sucursal o empresa); 422 `inv.verificacion.producto_en_conteo`, con `conteoId`,
>   `folio` y `estado`, si cambiaría la `existencia` de un producto que está en un conteo `abierto` o `cerrado` de ese
>   almacén (se cancela el conteo y después se recalcula); 422 `inv.verificacion.origen_inconsistente` si lo calculado
>   para reservado o en tránsito resulta negativo (se revisa el origen; no se fuerza); 401; 403.

### c) §5.1, «Convenciones comunes», Bitácora

Actual:
> […] la liberación manual de reservas, las aperturas, los movimientos manuales y toda autorización de negativo, sin
> secretos.

Propuesto: «[…] los movimientos manuales, **todo saldo recalculado** y toda autorización de negativo, sin secretos», y:
> El recálculo deja una entrada por saldo cambiado: entidad `inv_saldo`, acción `recalcular`, valores anteriores y
> nuevos de existencia, reservado y en tránsito, motivo, usuario y terminal. Sin costos. La verificación no escribe en
> bitácora: su rastro es la fila de `inv_verificacion`.

### d) §5.1, Eventos, y §12, fila «Eventos»

Actual: no hay evento de recálculo.

Propuesto: agregar `inv.saldo.recalculado`:
> Uno por saldo cambiado, en la misma transacción: `{ saldoId, conceptoId, almacenId, antes: { existencia, reservado,
> enTransito }, despues: { … }, ultimoMovimientoId, motivo, recalculadoEn }`, cantidades con cuatro decimales. No es
> un movimiento: quien suma movimientos no lo suma. La verificación no publica evento: no cambia ningún documento ni
> saldo.

El recálculo no publica `inv.movimiento.registrado` ni `inv.saldo.bajo_minimo` (duda V6).

### e) §5.1, permisos de INV, y pendiente T7

Actual:
> - **T7.** Rutas para consultar la verificación y ejecutar el recálculo de saldos.

Propuesto:
> - **T7.** Resuelta por la enmienda H-40.

En «Permisos de INV» se agrega `inv.saldo.recalcular` (alcance de sucursal; ver §3 de esta propuesta).

### f) §6, tabla de la API

Actual: sin filas de verificación.

| Operación | Ruta | Permiso |
|---|---|---|
| Última verificación y sus diferencias | `GET /inv/verificaciones/ultima` | `inv.existencia.consultar` |
| Verificar ahora | `POST /inv/verificaciones` | `inv.saldo.recalcular` |
| Recalcular saldos | `POST /inv/verificaciones/recalcular` | `inv.saldo.recalcular` |

### g) §9

Actual:
> Saldo distinto de la suma de movimientos | La verificación diaria lo registra en `inv_verificacion` y avisa; un
> administrador ejecuta el recálculo del saldo desde los movimientos. Nunca se edita un movimiento

Propuesto:
> Saldo distinto de su origen | La verificación (diaria o pedida a mano) lo registra en `inv_verificacion`; la
> diferencia se ve en Existencias. Quien tiene `inv.saldo.recalcular` recalcula con motivo (§5.1). Queda en bitácora y
> publica `inv.saldo.recalculado`. Nunca se edita un movimiento ni se escribe una cantidad a mano

### h) §12, «Interfaz» y «Casos de uso»

Actual (Interfaz):
> Consulta de existencia; kardex; carga de apertura; lista de reservas; lista de negativos; administración de almacenes

Propuesto: agregar `ConsultarVerificacion` y `RecalcularSaldos` a los casos de uso y, a la interfaz:
> En Existencias, «Verificación de saldos»: fecha de la última verificación, cuántos saldos revisó y cuántas
> diferencias halló; por diferencia, producto, almacén, valor guardado y valor según el origen. Con
> `inv.saldo.recalcular`: verificar ahora, marcar líneas, escribir el motivo, confirmar viendo antes y después, y
> recalcular. Si hay más diferencias que las mostradas, lo dice. Estado «nunca verificada», estado sin diferencias,
> errores en español con enlace al conteo que estorba. Todo operable con teclado.

### i) Documentos derivados

| Documento | Cambio |
|---|---|
| `EXP/02-requirements/permisos.md` §3.2 | Fila `inv.saldo.recalcular` según la opción aprobada |
| `EXP/04-architecture/catalogo-api.md` §4 y §7 | Las tres rutas, los dos códigos de error y `inv.saldo.recalculado` |
| `EXP/05-data-model/diccionario-datos.md`, `inv_verificacion` | `diferencias` es el total real; `detalle`, hasta 100 |
| `EXP/02-requirements/criterios-aceptacion.md` | AC-INV-11 |
| `EXP/09-testing/casos-prueba.md` y matriz | CP-INV-77 a 89; fila FR-INV-005 y la nota «siguen sin evidencia» |

FR-INV-005, BR-INV-001, BR-INV-002 y AC-INV-02 **no cambian**.

## 3. Permiso (recomendación; lo decide el dueño)

La consulta usa `inv.existencia.consultar` en todas las opciones: no muestra costos y quien consulta existencias debe
poder saber que una no es confiable. Lo que se elige es quién verifica a mano y recalcula.

| Opción | Quién | A favor y en contra |
|---|---|---|
| **P1 (recomendada)** | Permiso nuevo `inv.saldo.recalcular`, solo «Administrador de empresa» | Coincide con «un administrador ejecuta el recálculo» (§9) y con FR-INV-005 (ACT-02). En una sucursal sin administrador a la mano, la diferencia espera |
| P2 | El mismo permiso, también «Gerente de sucursal» | Se resuelve en la sucursal; amplía quién cambia un saldo |
| P3 | Reutilizar `inv.ajuste.autorizar` | Sin permiso nuevo, pero lo trae el Supervisor (con límite 0) y el límite no tiene sentido aquí. No se recomienda |

No se propone autorización de una segunda persona (428): el recálculo no sale de política ni elige cantidades; exige
permiso, motivo y bitácora (BR-CORE-003). Las copias de roles que ya tenga una empresa no reciben solas un permiso
nuevo (nota DEC-204 de `permisos.md`).

## 4. Criterio de aceptación y casos

```gherkin
# AC-INV-11 — FR-INV-005, BR-INV-001, BR-INV-002
Escenario: Una diferencia de saldo se ve y se reconcilia sin tocar movimientos
  Dado un producto cuyos movimientos suman 10 y cuyo saldo guardado, alterado por la prueba, dice 12
  Cuando se ejecuta la verificación
  Entonces la pantalla muestra la diferencia: guardado 12, según movimientos 10
  Cuando un usuario con permiso la recalcula con un motivo
  Entonces el saldo queda en 10 y los movimientos no cambiaron
  Y la bitácora guarda quién, cuándo, el motivo, 12 y 10
```

Las pruebas alteran el saldo directamente en la base de pruebas; el producto no ofrece cómo hacerlo.

| Caso | Preparación y acción | Pasa si |
|---|---|---|
| CP-INV-77 | Saldo alterado; verificar; consultar la última | Una diferencia con `detectado`, `vigente` y `persiste` verdadero; el saldo no cambió |
| CP-INV-78 | Sucursal sin verificación; sin diferencias | `verificacion` nula; después `diferencias` 0 y `datos` vacío |
| CP-INV-79 | Alterar existencia, reservado y en tránsito (con reserva parcialmente consumida y traspaso parcialmente recibido); recalcular | Los tres iguales al origen; la verificación siguiente da 0 |
| CP-INV-80 | Recalcular y comparar antes y después movimientos, reservas, traspasos, costo promedio y negativos pendientes | Ninguna fila cambió ni se agregó |
| CP-INV-81 | Fila de saldo faltante con movimientos; sucursal sin ninguna fila de saldo; almacén desactivado | Salen como diferencia; el recálculo crea o corrige el saldo |
| CP-INV-82 | 120 diferencias | `diferencias` 120, `detalle` y `datos` con 100; al recalcularlos y verificar, quedan 20 |
| CP-INV-83 | Recalcular un par que coincide; repetir con la misma clave; misma clave con otro cuerpo | `recalculado` falso sin bitácora ni evento; la misma respuesta con una sola bitácora y un solo evento; 422 `core.idempotencia.cuerpo_distinto` |
| CP-INV-84 | Sin sesión; con solo `inv.existencia.consultar`; con el permiso en otra sucursal; par de otra empresa; campo `existencia` en el cuerpo | 401; consulta 200 y los `POST` 403; 403; 404 sin escribir; el campo no tiene efecto |
| CP-INV-85 | Producto en conteo `abierto` y en `cerrado`, con existencia distinta; cancelar el conteo y repetir. Y otro con solo reservado distinto | 422 `producto_en_conteo` sin escribir nada; después recalcula. El segundo recalcula con el conteo vivo |
| CP-INV-86 | Dos líneas, la segunda inválida; motivo vacío; 101 líneas; línea repetida; reservado calculado negativo | Error correspondiente y la primera tampoco cambia |
| CP-INV-87 | Recálculo a la vez que salidas, entradas, reservas y recepciones del mismo producto, repetido | Al final saldo = suma de su origen; sin abrazo mortal ni error 500 |
| CP-INV-88 | Suma de movimientos menor que lo reservado, y menor que cero | Se aplica; `disponibleNegativo` verdadero; no se crea negativo pendiente |
| CP-INV-89 | Pantalla: nunca verificada, sin diferencias, con diferencias, sin permiso de recalcular, error de conteo; todo con teclado | Se completa sin ratón; sin permiso no hay acciones; mensajes en español |

Regresión: AC-INV-02, CP-INV-01, CP-INV-02, `TareasPruebas`, las dos pruebas de propiedad del libro y las
comprobaciones de datos tras migrar o restaurar. P-02 mide la verificación a mano con volumen realista (2 millones de
movimientos) y reporta el tiempo; esta enmienda no fija meta.

## 5. Mutaciones que deben morir

1. Sumar sin `sentido`.
2. Sumar antes de bloquear la fila de saldo, o bloquear sin `FOR UPDATE`.
3. Contar reservas no activas, o ignorar lo consumido.
4. Omitir en el tránsito lo recibido, lo dañado o lo liberado.
5. Quitar el filtro de empresa o de sucursal en la suma o en la actualización.
6. Quitar o cambiar por el de consulta el permiso de cualquiera de los dos `POST`.
7. Escribir bitácora o evento fuera de la transacción, o escribirlos cuando no hubo cambio.
8. Aplicar las líneas válidas cuando otra falla.
9. Recalcular la existencia con un conteo `abierto` o `cerrado`.
10. Devolver como total el número de renglones del `detalle` (tope de 100).

## 6. Contratos, datos y plan técnico (a confirmar en la ficha)

- Rutas, permiso, errores y evento nuevos, los de §2. Ningún contrato en proceso cambia.
- Migración: **ninguna propuesta**. El permiso se declara en el módulo. `detalle` guardado hoy tiene los nombres del
  registro `DiferenciaDeSaldo`; la lectura debe aceptar las filas anteriores.
- Bloqueo: el recálculo toma solo filas de `inv_saldo`, en el mismo orden que `UnidadDeLibro` (concepto y almacén), y
  no toma `inv_costo`; la transacción es `READ COMMITTED`, así que la suma posterior al bloqueo ve lo confirmado.
  `UnidadDeLibro.BloquearAsync` rechaza almacenes inactivos y productos sin existencias: no sirve tal cual.
- Tiene que probarse que todo lo que cambia reservas o tránsito bloquea antes la fila de saldo.
- Con el módulo deshabilitado rigen las reglas comunes; no se agregan rutas a la lectura histórica de DEC-212.

## 7. Tamaño y reservas propuestas

Dos iteraciones **complejas** (DEC-104), como en P-02 y P-03: inventario, concurrencia y permiso; revisor y segunda
revisión (DEC-170). Los documentos de §2 se aplican antes de programar. Rutas bajo `refaccionarias-platform/`.

**P-02, servidor (M):**

- `src/backend/Modulos/Inventarios/Inventarios.Aplicacion/Tareas.cs`, `VerificacionDeDatos.cs` y un archivo nuevo
  `Verificaciones.cs`
- `src/backend/Modulos/Inventarios/Inventarios.Api/InventariosModulo.cs`, `TareasPeriodicasDeInventarios.cs` y un
  archivo nuevo `RutasDeVerificacion.cs`
- `src/backend/Modulos/Inventarios/Inventarios.Contratos/DeclaracionInventarios.cs`,
  `Inventarios.Dominio/ErroresInventarios.cs` y `LEEME.md`
- `src/backend/Pruebas/Integracion/Inventarios/VerificacionSaldosPruebas.cs` (nuevo) y `TareasPruebas.cs`
- `src/backend/Pruebas/Arquitectura/Cuentas/CuentasDeInventarios.cs`
- `EXP/`: SPEC-INV-001, `permisos.md`, `catalogo-api.md`, `diccionario-datos.md`, `criterios-aceptacion.md`,
  `casos-prueba.md`, matriz de trazabilidad y la solicitud de cambio; ficha de la iteración

**P-03, pantalla (M):**

- `src/frontend/aplicacion/src/app/inventarios/`: `verificacion.ts` y `verificacion.spec.ts` (nuevos), `rutas.ts`,
  `rutas.spec.ts`, `permisos.ts`, `LEEME.md`
- `src/frontend/bibliotecas/nucleo/inventarios/`: `inventarios.servicio.ts` y su spec, `inventarios.tipos.ts`,
  `inventarios.mensajes.ts`
- `src/frontend/aplicacion/src/app/cascaron/secciones.ts` solo si el plan muestra que hace falta

Choques a revisar al lanzar: `permisos.md` (IT-366, abierta hoy); `catalogo-api.md` (una iteración a la vez); P-16
(H-37, mismo módulo). Al planear se confirma si alguna prueba enumera los permisos de INV fuera de estas rutas.

## 8. Dudas, con recomendación

| # | Duda | Recomendación |
|---|---|---|
| V1 | Quién verifica a mano y recalcula (§3) | P1: permiso nuevo, solo Administrador de empresa |
| V2 | Diferencia en un producto con conteo `abierto` o `cerrado`: la foto salió del saldo errado | Rechazar el recálculo de existencia hasta cancelar el conteo y volver a contar. Alternativa: permitirlo con aviso |
| V3 | El costo promedio pudo calcularse con la existencia errada | No recalcularlo (BR-INV-008: el costo pasado no se recalcula). Si se detecta un costo mal, requiere regla propia |
| V4 | Movimientos registrados mientras el saldo estaba mal guardan una `existencia_resultante` errada, que no se puede editar. La valuación a fecha y reportes la usan: pueden seguir sin cuadrar con el saldo recalculado hasta el siguiente movimiento del producto en ese almacén, y las fechas pasadas quedan así | No tocar movimientos. Abrir una ficha aparte para que valuación y reportes calculen la existencia sumando movimientos (cambia consultas con meta de rendimiento) y decidir si entra en E1. Esta enmienda no la incluye |
| V5 | El recálculo puede dejar existencia negativa o menor que lo reservado | Aplicarlo y señalarlo: los movimientos mandan. Las reservas se liberan con su ruta y la existencia real se arregla con conteo. No se crea negativo pendiente ni autorización |
| V6 | ¿El recálculo debe avisar si deja el producto bajo el mínimo? | No en E1: se ve en el reporte y la sugerencia (relacionado con H-41) |
| V7 | Quién revisa la pantalla y cada cuándo; en E1 no hay aviso al usuario | Asignar a un responsable y anotarlo en el procedimiento de operación; el aviso en pantalla, fuera de esta enmienda |

## 9. Texto de aceptación (para copiar)

> Apruebo la enmienda H-40 de `docs/enmiendas/propuesta-H-40.md` (§2 a §6): consulta de diferencias, verificación a
> mano y recálculo del saldo desde su origen, sin editar movimientos, con el permiso nuevo `inv.saldo.recalcular` solo
> para el Administrador de empresa (opción P1), motivo, bitácora y evento `inv.saldo.recalculado`; AC-INV-11,
> CP-INV-77 a 89 y las recomendaciones V1 a V7, incluida la ficha aparte de V4, cuya entrada en E1 decidiré con esa
> ficha. Regístralo como decisión y solicitud de cambio. No acepto con esto ningún otro punto.
