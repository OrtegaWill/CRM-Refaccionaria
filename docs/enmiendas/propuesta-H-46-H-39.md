# Propuesta de enmiendas: H-46 (conteo físico) y H-39 (historial de accesos)

**Estado: PROPUESTA. Nada rige hasta que el dueño del producto la apruebe.** Fecha: 2026-12-05.
Origen: DEC-219 (H-46 A y H-39 A) y DEC-225 (preparar las enmiendas y presentarlas). `EXP/` es
`refaccionarias-platform/docs/`. El código se leyó en `origin/main` (`94af2ee3`); no se compiló ni se corrieron pruebas.
Al aprobarse, cada una se registra como decisión y solicitud de cambio (siguiente número SC libre) y se aplica en el
orden de `EXP/10-sdd/control-cambios.md` §3. Los números AC y CP propuestos se confirman al integrar.

---

## 1. H-46. Conteo físico: cortar los movimientos en la captura de cada línea

### 1.1 Defecto

Hay 10; a las 9 se cuentan 10; a las 10 se venden 2; a las 11 se cierra. Hoy el sistema calcula +2 y, al autorizar,
queda en 10 con 8 en el anaquel. Con una entrada sale un faltante falso (`docs/hallazgos/2026-12-05-conteos.md`, C-1).
El código cumple la especificación; lo que cambia es la regla.

### 1.2 Texto actual y texto propuesto

Todo en `EXP/08-specifications/inventarios/SPEC-INV-002-conteos-ajustes-traspasos.md`, salvo donde se indica.

**a) §5.1, «Conteos», agregar un producto en la captura**

Actual:
> Un concepto que no está en la foto (se encontró algo no esperado) se agrega con `existenciaFoto: 0`.

Propuesto:
> Un concepto que no está en la foto (se encontró algo no esperado) se agrega en su primera captura. Su
> `existenciaFoto` es la existencia que el sistema tenía de ese concepto en el almacén **al abrir el conteo** (la
> existencia al capturar menos la suma con signo de sus movimientos desde la apertura); es cero si no tenía. Desde
> ahí se trata como cualquier otra línea.

**b) §5.1, «Conteos», `POST /inv/conteos/{id}/capturar`**

Actual:
> Una captura nueva de un mismo concepto **reemplaza** la anterior y deja la anterior en bitácora (duda T3).

Propuesto:
> Una captura nueva de un mismo concepto **reemplaza** la anterior y deja la anterior en bitácora (duda T3). Cada
> captura fija el **corte** de las líneas que incluye: en la misma transacción, `movimientosDurante` queda como la
> suma con signo de los movimientos del concepto en el almacén registrados desde la apertura y confirmados antes de
> esa captura. Una recaptura mueve el corte. Las líneas que no van en la petición conservan el suyo. El corte es el
> momento en que el servidor guarda la captura, no el que declare la terminal. Mientras el conteo está `abierto`, el
> valor se sigue omitiendo (conteo ciego).

**c) §5.1, «Conteos», `POST /inv/conteos/{id}/cerrar`**

Actual:
> Calcula por línea `diferencia = cantidadContada − (existenciaFoto + movimientosDurante)`, donde
> `movimientosDurante` es la suma con signo de los movimientos del concepto en el almacén entre la apertura y el
> cierre (§6.1, §8). Una línea sin captura queda `noContado: true` y **no genera diferencia** (duda N2).

Propuesto:
> Calcula por línea `diferencia = cantidadContada − (existenciaFoto + movimientosDurante)`, donde
> `movimientosDurante` es la suma con signo de los movimientos del concepto en el almacén **entre la apertura y la
> captura vigente de esa línea**. Los movimientos posteriores a la captura no entran en la diferencia. Una línea sin
> captura queda `noContado: true`, sin `movimientosDurante` y **sin diferencia** (duda N2). Si alguna línea capturada
> no tiene corte (capturada antes de este cambio), responde 422 `inv.conteo.recaptura_requerida` con
> `lineas: [ { lineaId, conceptoId, codigo } ]` y no cierra: se vuelven a capturar esas líneas o se cancela el conteo.

Errores actuales: 409 `inv.conteo.transicion_invalida`; 422 `inv.conteo.sin_capturas`. Se agrega el de arriba.

**d) §6, punto 1**

Actual:
> Conteo: al abrir se toma una foto de la existencia por producto; la captura es ciega; al cerrar se calcula la
> diferencia contra la foto ajustada por los movimientos ocurridos durante el conteo; la autorización genera los
> ajustes con folio.

Propuesto:
> Conteo: al abrir se toma una foto de la existencia por producto; la captura es ciega; al cerrar se calcula la
> diferencia contra la foto ajustada, línea por línea, por los movimientos ocurridos entre la apertura y la captura
> de esa línea; la autorización genera los ajustes con folio.

**e) §8, primer punto**

Actual:
> Movimientos durante el conteo: se informan y se descuentan del cálculo.

Propuesto:
> Movimientos durante el conteo: los ocurridos entre la apertura y la captura de la línea se informan y se descuentan
> del cálculo; los posteriores a la captura no cambian la diferencia, porque el ajuste se aplica como delta sobre la
> existencia vigente.

**f) Enmienda DEC-195, R27-4**

Actual:
> **R27-4.** No cambia: lo no contado no se ajusta (DEC-127 punto 1); `diferencia = contado − (foto + movimientos
> durante)`; movimientos de venta o compra entre el cierre y la autorización no afectan la diferencia (es un delta).

Propuesto: se conserva el texto y se agrega:
> «Movimientos durante» son los ocurridos entre la apertura y la captura vigente de cada línea (enmienda H-46).

R27-1 a R27-3 y DEC-196 no cambian.

**g) Documentos derivados**

| Documento | Actual | Propuesto |
|---|---|---|
| `EXP/02-requirements/casos-uso.md`, UC-INV-04 | «Movimientos durante el conteo: se avisa y se recalcula» | «Movimientos entre la apertura y la captura de la línea: se informan y se descuentan; los posteriores no cambian la diferencia» |
| `EXP/03-business-processes/procesos-inventario.md` §3 | «Si hubo movimientos del producto durante el conteo, el sistema lo señala y recalcula la diferencia.» | «Si hubo movimientos del producto entre la apertura y la captura de su línea, el sistema los señala y los descuenta de la diferencia.» |
| `EXP/05-data-model/diccionario-datos.md`, `inv_conteo_linea` | `movimientos_durante` sin nota (el código la llena al cerrar) | Se llena en cada captura: movimientos desde la apertura hasta la captura vigente |
| `EXP/04-architecture/catalogo-api.md`, `/inv/conteos` | Sin `recaptura_requerida` | Agregar el error y el significado de `movimientosDurante` |
| `EXP/09-testing/casos-prueba.md` y matriz | — | CP-INV-69 a 76 |

FR-INV-009, BR-INV-005 y AC-INV-07 **no cambian**.

### 1.3 Criterios de aceptación

Se agrega a `EXP/02-requirements/criterios-aceptacion.md`:

```gherkin
# AC-INV-10 — FR-INV-009, BR-INV-005
Escenario: Una venta después de contar no es un sobrante
  Dado un conteo abierto de un producto con existencia 10
  Y se capturan 10 piezas
  Cuando se venden 2 y después se cierra el conteo
  Entonces la diferencia de la línea es 0
  Y la existencia sigue en 8
```

| Caso | Preparación y acción | Pasa si |
|---|---|---|
| CP-INV-69 | Foto 10; capturar 10; salida de 2; cerrar | `movimientosDurante` 0, diferencia 0, existencia 8 |
| CP-INV-70 | Foto 10; capturar 10; entrada de 5; cerrar | Diferencia 0 (sin faltante falso), existencia 15 |
| CP-INV-71 | Foto 10; salida de 2; capturar 7; cerrar; autorizar | `movimientosDurante` −2, diferencia −1, existencia 7 |
| CP-INV-72 | Capturar 10; salida de 2; recapturar 8; cerrar | `movimientosDurante` −2, diferencia 0; la captura anterior queda en bitácora |
| CP-INV-73 | Dos líneas capturadas antes y después de una salida de cada producto; capturar la segunda no reenvía la primera | Cada línea usa su propio corte |
| CP-INV-74 | Producto fuera del alcance, con 6 al abrir; salida de 1; capturar 5; salida de 2; cerrar. Y otro sin existencia, capturado con 3 | El primero: foto 6, movimientos −1, diferencia 0. El segundo: foto 0, diferencia +3 |
| CP-INV-75 | Salida y captura del mismo producto a la vez, repetido | La salida queda toda antes o toda después del corte; en ambos órdenes la diferencia es coherente con `movimientosDurante`; sin error 500 |
| CP-INV-76 | Línea con captura y sin corte (insertada por la prueba); cerrar; recapturar; cerrar | Primero 422 `recaptura_requerida` y el conteo sigue `abierto`; después cierra |

Regresión que debe seguir pasando: AC-INV-07, CP-INV-62 a 68 y conteo ciego (los tres campos omitidos en `abierto`).

**Mutaciones que deben morir:** calcular el corte al cerrar; no actualizar el corte al recapturar; mover el corte de
líneas que no van en la petición; dejar en cero la foto del producto agregado; leer el saldo sin bloqueo en la captura.

### 1.4 Contratos, permisos y migración

- Rutas y cuerpos: sin rutas nuevas ni campos nuevos. Cambia el significado de `movimientosDurante` y, para el
  producto agregado, el valor de `existenciaFoto`. Error nuevo: 422 `inv.conteo.recaptura_requerida`.
- Permisos: sin cambios (`inv.conteo.ejecutar`, `inv.ajuste.autorizar`).
- Migración: **ninguna propuesta**. La columna `movimientos_durante` ya existe y admite nulo; pasa a escribirse en la
  captura. Eso permite reconocer las líneas capturadas antes del cambio.
- Eventos: sin eventos nuevos ni campos nuevos en los de conteo.
- Datos existentes: los conteos `cerrado`, `autorizado` o `cancelado` no se recalculan (ver duda C4).
- Plan técnico (a confirmar en la ficha): leer el saldo con bloqueo dentro de la transacción de captura, en orden fijo
  de concepto, y revisar el orden de bloqueos frente al libro de movimientos; probar con un conteo de volumen realista.

### 1.5 Tamaño y archivos reservados

Una iteración **compleja** (inventario y concurrencia), mediana-chica: servidor y un ajuste de pantalla. Con revisor y
segunda revisión por ser inventario (DEC-170).

Rutas bajo `refaccionarias-platform/`:

- `src/backend/Modulos/Inventarios/Inventarios.Aplicacion/Conteos.cs`
- `src/backend/Modulos/Inventarios/Inventarios.Dominio/ErroresInventarios.cs`
- `src/backend/Pruebas/Integracion/Inventarios/ConteosPruebas.cs` y un archivo nuevo `ConteosCortePruebas.cs`
- `src/frontend/aplicacion/src/app/inventarios/conteo-detalle.ts` y `conteo-detalle.spec.ts` (rótulo «Movimientos hasta
  la captura», línea sin contar y aviso de recaptura)
- `src/frontend/bibliotecas/nucleo/inventarios/inventarios.mensajes.ts`
- Documentos de §1.2 y la ficha de la iteración

Choques vistos en ramas locales: `conteo-detalle.ts` y su spec (IT-324, IT-330, IT-352); `inventarios.mensajes.ts`
(IT-345); `catalogo-api.md` (IT-338). Las pantallas se programan sobre ellas o después de integrarlas.

### 1.6 Dudas de negocio abiertas

- **C1. Cuándo se contó frente a cuándo se guardó.** El corte es el guardado. Si se cuenta en papel, o se acumulan
  lecturas sin guardar, y en medio se vende, la diferencia vuelve a salir mal. ¿Qué procedimiento se exige?
- **C2. Conteo del mismo producto en varios momentos.** La pantalla permite sumar piezas a lo ya contado y el total
  reemplaza lo anterior; con esta regla el corte es el del último guardado, aunque parte se haya contado antes de una
  venta. Opciones: procedimiento (contar el producto de una vez), aviso en pantalla cuando haya movimientos desde la
  captura anterior, o guardar parciales con su propio corte (cambio mayor, no incluido).
- **C3. Registro y mercancía desfasados.** Venta confirmada con la pieza todavía en el anaquel, o entrada acomodada
  antes de registrarse. ¿Se permite durante un conteo y qué debe hacer quien cuenta?
- **C4. Conteos ya `cerrado` y sin autorizar al instalar el cambio.** Su diferencia salió con la regla anterior. La
  propuesta no los recalcula. ¿Basta con que quien autoriza los revise, o deben cancelarse y contarse de nuevo?

---

## 2. H-39. Consulta del historial de accesos (FR-CORE-006)

### 2.1 Hueco

FR-CORE-006 pide «Historial de accesos» (E1). Los intentos y sesiones se guardan en `core_sesion` y existe el caso de
uso `ConsultarHistorialDeAccesos`, pero no hay ruta ni pantalla, y SPEC-CORE-001 no las define. El cierre remoto de
sesiones queda fuera de E1 (H-30 B) y no entra aquí.

### 2.2 Texto actual y texto propuesto

En `EXP/08-specifications/core/SPEC-CORE-001-organizacion-acceso.md`.

**a) §2, «Incluye»**

Actual:
> […] inicio y cierre de sesión; bloqueo por intentos; bloqueo de pantalla manual […]

Propuesto: agregar después de «bloqueo por intentos»:
> consulta del historial de accesos de un usuario;

**b) §5, tabla de contratos**

Actual: no hay fila para el historial.

Propuesto:

| Operación | Ruta | Permiso |
|---|---|---|
| Historial de accesos de un usuario | `GET /core/usuarios/{id}/accesos?pagina&tamano` | `core.usuario.administrar` |

**c) Sección nueva «5.1 Historial de accesos (FR-CORE-006)»**

> - **Quién lo ve:** quien tiene `core.usuario.administrar` con alcance de toda la empresa, igual que el resto de
>   `/core/usuarios` (DEC-099). No hay permiso nuevo.
> - **De quién:** de un usuario visible para la empresa de la sesión (DEC-091). Otro usuario, de otra empresa u
>   organización, responde 404 `core.no_existe`, igual que uno inexistente.
> - **Qué filas:** solo las de sucursales de la empresa de la sesión (BR-CORE-001). Los accesos del mismo usuario en
>   sucursales de otra empresa no se devuelven ni se cuentan. **Provisional (duda A2):** las filas sin sucursal no se
>   devuelven.
> - **Respuesta:** `{ datos, pagina, tamano, total }`, tamaño máximo 200, del más reciente al más antiguo.
> - **Elemento:** `{ id, usuarioId, sucursalId, estado: "activa"|"cerrada"|"rechazada", motivo, fecha, cerradaEn,
>   dispositivoId }`. `fecha` es la del inicio o del intento. Una sesión vencida que nadie cerró se sigue informando
>   como `activa`: el estado es el guardado, no indica que alguien esté conectado. Las renovaciones no agregan filas.
> - **Nunca se devuelve** contraseña, token, resumen de token ni dato de la prueba de posesión. La respuesta lleva
>   `Cache-Control: no-store`.
> - **Solo lectura:** no crea, cambia ni borra filas; no cierra sesiones (H-30 B).
> - **Errores:** 400 `core.peticion_mal_formada` (paginación); 401; 403 `core.permiso.denegado`; 404 `core.no_existe`.

**d) §9, agregar**

> El motivo real de un rechazo solo se muestra en el historial de accesos, a quien puede administrar usuarios; la
> respuesta al inicio de sesión sigue sin revelarlo.

**e) §11, «Casos de uso» e «Interfaz»**

Actual (Interfaz):
> Cascarón de la aplicación: inicio de sesión, menú por módulos habilitados y permisos, bloqueo de pantalla;
> administración de usuarios, roles y sucursales; asistente inicial

Propuesto: agregar `ConsultarHistorialDeAccesos` a los casos de uso y, a la interfaz:
> En el detalle del usuario, sección «Historial de accesos»: fecha y hora, resultado, motivo en español, sucursal y
> terminal, con paginación y operable con teclado.

**f) §3, «Criterios de aceptación»**

Actual: `AC-CORE-01, 02; CP-CORE-50 a 53`. Propuesto: `AC-CORE-01, 02, 09; CP-CORE-50 a 53, 61 a 66`.

**g) Documentos derivados:** `catalogo-api.md` (fila `/core/usuarios`), `criterios-aceptacion.md`, `casos-prueba.md` y
matriz de trazabilidad de FR-CORE-006. El texto de FR-CORE-006 no cambia.

### 2.3 Criterios de aceptación

```gherkin
# AC-CORE-09 — FR-CORE-006, BR-CORE-001
Escenario: El administrador consulta el historial de accesos de un usuario
  Dado un usuario que entró una vez y falló otra con contraseña equivocada
  Cuando un administrador de la empresa consulta su historial
  Entonces ve los dos registros, el más reciente primero, con resultado, motivo, sucursal, terminal y hora
  Y no ve ninguna contraseña ni token
```

| Caso | Acción | Pasa si |
|---|---|---|
| CP-CORE-61 | Un acceso aceptado, un cierre y un rechazo; consultar | Los registros con su estado y motivo, en orden descendente |
| CP-CORE-62 | Sin sesión; con sesión sin el permiso; con el permiso solo en una sucursal | 401; 403; 403 |
| CP-CORE-63 | Usuario de otra empresa u organización; identificador inexistente | 404 `core.no_existe` en ambos, con el mismo cuerpo salvo los datos de rastreo |
| CP-CORE-64 | Usuario con accesos en sucursales de dos empresas | Cada administrador ve y cuenta solo los de la suya |
| CP-CORE-65 | Más registros que una página; `tamano` fuera de rango | `total` correcto, sin repetidos ni huecos; el tamaño se acota según la convención de listas |
| CP-CORE-66 | En pantalla: abrir el detalle, ver la sección y paginar solo con teclado; usuario sin registros; error del servidor | Se completa sin ratón; hay estado vacío y mensaje de error |

**Mutaciones que deben morir:** quitar el permiso de la ruta; quitar la comprobación de visibilidad del usuario; quitar
el filtro de empresa; agregar un resumen de token a la respuesta.

### 2.4 Contratos, permisos y migración

- Ruta nueva: `GET /api/v1/core/usuarios/{id}/accesos`. El caso de uso pasa de `limite` a página y total, y recibe la
  empresa de la sesión; se ajustan las pruebas que hoy lo llaman.
- Permisos: ninguno nuevo; `permisos.md` y las semillas no cambian.
- Migración: ninguna prevista; existe el índice `ix_core_sesion_usuario_id_creado_en`. Confirmar con volumen.
- Eventos y contratos entre módulos: ninguno. CORE entrega `dispositivoId` y no lee tablas de SYN (ver duda A4).

### 2.5 Tamaño y archivos reservados

Una iteración chica: una ruta de lectura y una sección de pantalla. La hoja H-39 la estimó «simple una vez enmendada»;
se **propone tratarla como compleja** (aislamiento entre empresas y permiso; DEC-104: ante la duda, compleja).

Rutas bajo `refaccionarias-platform/`:

- `src/backend/Modulos/Core/Core.Api/RutasDeUsuarios.cs`
- `src/backend/Modulos/Core/Core.Aplicacion/CasosDeUsoDeSesion.cs`, `PuertosDeSesion.cs`, `Respuestas.cs`
- `src/backend/Modulos/Core/Core.Infraestructura/Repositorios/Repositorios.cs`
- `src/backend/Pruebas/Integracion/Core/SesionPruebas.cs` y un archivo nuevo `HistorialDeAccesosPruebas.cs`
- `src/frontend/aplicacion/src/app/administracion/usuarios/usuario-detalle.{ts,html}`, un componente nuevo con su spec
  en la misma carpeta
- `src/frontend/bibliotecas/nucleo/administracion/administracion.servicio.ts`, `administracion.tipos.ts` y spec
- Documentos de §2.2 y la ficha de la iteración

Choques: `administracion/usuarios/` está reservada por IT-354 (y la tocan IT-335 e IT-339); `catalogo-api.md` la toca
IT-338. La parte de pantalla espera a que se liberen.

### 2.6 Dudas de negocio abiertas

- **A1. Quién más lo ve.** FR-CORE-006 nombra «Todos» y ACT-02. ¿Cada usuario debe ver su propio historial? ¿Algún otro
  rol? La propuesta solo cubre al administrador.
- **A2. Filas sin sucursal** (hoy, el desbloqueo por comando del servidor). La propuesta no las muestra, de forma
  provisional. ¿Deben verse y quién las ve? DEC-220 resolvió algo parecido solo para la bitácora.
- **A3. Cuánto se conserva.** `modelo-fisico.md` §8 dice: «Purga de sesiones cerradas a los 90 días; el historial de
  accesos queda en bitácora». En el código leído no se encontró esa purga ni que el inicio de sesión escriba en la
  bitácora. Hay que decidir qué rige; la enmienda no purga ni cambia la conservación.
- **A4. Nombre de la terminal.** La consulta entrega su identificador. Mostrar el nombre exige un contrato nuevo hacia
  CORE o consultar la lista de equipos, que pide otro permiso. ¿Basta el identificador abreviado cuando no hay permiso?
- **A5. Intentos que no son de un usuario conocido** (nombre inexistente o equipo no autorizado) no aparecen en el
  historial de nadie. ¿Se necesita una vista general?
- **A6. Filtros por fecha o exportación.** No se incluyen.

---

## 3. Texto de aceptación (para copiar)

Puede borrar el punto 1 o el 2 si no lo acepta.

> Apruebo de `docs/enmiendas/propuesta-H-46-H-39.md`:
> 1) La enmienda H-46 (§1.2 a §1.4): los movimientos del conteo se cuentan entre la apertura y la captura vigente de
> cada línea; el producto agregado toma como foto su existencia al abrir; una captura anterior al cambio sin corte
> obliga a recapturar o cancelar; los conteos ya cerrados no se recalculan; AC-INV-10 y CP-INV-69 a 76. Las dudas C1 a
> C4 quedan abiertas.
> 2) La enmienda H-39 (§2.2 a §2.4): ruta y pantalla de historial de accesos para quien tiene
> `core.usuario.administrar` con alcance de toda la empresa, solo con los registros de las sucursales de esa empresa;
> de forma provisional, sin las filas sin sucursal; AC-CORE-09 y CP-CORE-61 a 66. Las dudas A1 a A6 quedan abiertas.
> Regístralo como decisión y solicitud de cambio. No acepto con esto ningún otro punto.
