# Guion de demostración de E2, taller (IT-582 parte B; unos 25 minutos)

Para que el dueño recorra en pantalla: **recibir, diagnosticar, presupuestar, autorizar, asignar, surtir, trabajar, revisar
calidad, cerrar, cobrar y entregar**. Escrito el 2026-12-13 leyendo el código de las pantallas, los permisos y el generador
de la demo; **no se recorrió en pantalla**. Si algo no coincide, anótelo: es lo que se busca. Esta demo no acepta nada por
sí sola.

> Todo es ficticio. No capture nombres, teléfonos, placas, firmas, fotografías ni contraseñas reales: el repositorio es público.

Puesto al día el 2026-12-26 contra `main` (IT-953): cada ruta, botón y etiqueta citados se comprobó con `git grep` en
`src/frontend/aplicacion/src/app/taller/` y `src/backend/Modulos/Reportes/`.

**Cotejado de nuevo el 2026-12-31 contra `main` `dac9f6360` (IT-1403):** cada texto citado entre «» o en negritas que sea
de pantalla se buscó en `src/frontend/aplicacion/src/app/` (sin `.spec.ts`) y, para los nombres de reportes, en
`src/backend/Modulos/Reportes/`; se apoyó en el manual de Taller (`refaccionarias-platform/docs/manual-usuario/taller/`) y
en los recorridos `taller` y `taller-ejemplos`, que hacen este mismo flujo de la recepción a la entrega. Este guion
**sigue sin recorrerse en pantalla** por una persona.

**Comprobantes de prueba:** el comprobante de recepción y el de entrega llevan la marca «DOCUMENTO DE PRUEBA» (marca
provisional, D-T5 y DEC-235). No la anote como defecto.

**El paquete:** **Terminar el trabajo** (IT-601) y **Cancelar línea** (IT-602) están en `main` desde el 2026-12-13, y desde
DEC-336 el Taller va encendido en toda instalación. Si aun así el paquete instalado no los trae, la orden nueva se queda
en «En proceso» (paso 15): anótelo, salte el paso 15b y, en la parte B, use una orden del historial que ya esté en control
de calidad.

Bloques de unos 5 minutos: **Parte A** (pasos 1 a 11), **Parte A, continuación** (12 a 15b), **Parte B** (16 a 20), **Parte B,
continuación** (21 a 24). El **Extra** solo si sobra tiempo. El «Antes» no cuenta.

## Antes (no cuenta en el tiempo)

1. **Instale la demostración** (modo 3) con `docs/Demo-BD/guia-instalacion-demo.md`. Trae el Taller encendido
   (IT-589, DEC-336), el historial de taller (IT-583) y las listas de verificación de ingreso y de calidad (IT-719).
   Recargue la página después de instalar. Si no aparece el menú **Taller**, pare y anótelo.
2. **Active la PC** con el código que muestra el instalador y **guarde las contraseñas temporales** (se muestran una vez).
   Cada usuario la cambia en su primer acceso.
3. **Usuarios de este guion** (técnicos: `phernandez` es Pedro Hernández Cortés; `jdominguez`, Javier Domínguez Reyes; `acisneros` y `rocampo` son los otros dos técnicos):

| Usuario | Rol | Pasos |
|---|---|---|
| `esalinas` | Asesor de servicio | recibe, presupuesta, registra la autorización, cierra, entrega |
| `arosales` | Jefe de taller | asigna, diagnostica, crea la actividad, termina el trabajo |
| `bramirez` | Almacenista | surte |
| `phernandez` | Mecánico | trabaja |
| `lmendez` | Gerente de sucursal | tablero, control de calidad |
| `druiz` | Cajero | cobra |

Para cambiar de usuario: **Cerrar sesión** y entre con el siguiente. Las órdenes del historial tienen fechas pasadas: es
normal verlas «Retrasada».

## Parte A: una orden nueva, hasta control de calidad

La unidad de ejemplo es la placa `32-AK-4D` (generada, con historial y sin orden abierta en la demo de 75 días).

| # | Usuario · pantalla | Qué hacer | Qué debe ver | Pasa / falla |
|---|---|---|---|---|
| 1 | `esalinas` · **Taller → Órdenes** | En «Buscar orden» escriba `32-AK-4D` | Órdenes anteriores de la unidad. Anote el **cliente** | |
| 2 | ídem · **Taller → Recibir unidad**, «Cliente y unidad» | En «Buscar cliente» escriba el cliente anotado, **Elegir**; en «Unidad», unidad `32-AK-4D`; **Ver el expediente de la unidad**; **Siguiente** | Historial y garantías de la unidad, sin perder lo capturado. Si avisa de una orden abierta al final, use **Abrir otra orden** | |
| 3 | ídem · «Motivo y síntomas» y «Ficha de la unidad» | En «Motivo de ingreso», «Ruido al frenar»; **Siguiente**; «Lectura de uso» `900000`, «Nivel de combustible» 1/2, «Fecha prometida» de mañana (`AAAA-MM-DD`); **Siguiente** | Si la lectura es menor que la última, al abrir pide una nota (**Abrir con la nota**) | |
| 3b | ídem · «Lista de verificación» | Conteste cada punto marcado «(obligatorio)» (**Sí**/**No** o **Bien**/**Regular**/**Mal**, según el punto); **Siguiente** | El paso aparece porque la demo trae una lista de ingreso vigente; sin contestar los obligatorios no avanza | |
| 4 | ídem · «Pertenencias y daños», «Revisar y abrir» | Tipo «Daño», descripción «Raspón en defensa», **Agregar**, **Siguiente**, **Abrir orden** | Nace el folio (anótelo: **T**) | |
| 5 | ídem · «Fotografías», «Firma o motivo» | **Continuar a la firma**; en «Forma de aceptación», «No firma: motivo»; en «Motivo por el que no firma», «Demostración»; **Continuar sin firma**; **Terminar y ver la orden** | «Comprobante de recepción» con la marca «DOCUMENTO DE PRUEBA»; ficha de la orden en «Recibida» con «Sin aceptación» | |
| 6 | `arosales` · **Taller → Órdenes** → **T** → **Asignar** | Papel **Diagnóstico**, técnico Pedro, «Bahía 1 · Frenos», **Guardar asignación**, **Cerrar** | La orden pasa a «En diagnóstico» | |
| 7 | ídem · pestaña **Diagnóstico** | **Agregar hallazgo**: «Balatas gastadas», gravedad Media, clase Necesario, **Guardar hallazgo** | Hallazgo 1 en la lista | |
| 8 | `esalinas` · ficha de **T**, pestaña **Presupuesto** | **Crear presupuesto**; **Agregar línea**, «Tipo de línea» Mano de obra, en «Buscar en el catálogo» `MO-FRENOS` y **Buscar**, cantidad `1`, «Hallazgo que atiende (opcional)» el 1, **Agregar al presupuesto** | Precio de lista 850.00; subtotal, impuestos y total | |
| 9 | ídem | **Agregar línea** tipo Refacción: busque `filtro`, elija una con existencia, cantidad `1`, **Agregar al presupuesto** | La línea dice «Disponible: …» sin «Faltan». Si dice «Faltan», **Retirar** y elija otra | |
| 10 | ídem | **Presentar al cliente por …** (anote el total: **P**) | La orden pasa a «Presupuestada» | |
| 11 | ídem · **Autorización del cliente** | «Autoriza» en las dos líneas; nombre ficticio, medio **Teléfono**, «Nota de lo conversado»; **Registrar la decisión del cliente**, **Cerrar** | «Autorizada»; total autorizado = **P**; la refacción queda reservada 1, por surtir 1. No sale inventario todavía | |
| 12 | `arosales` · ficha de **T** → **Asignar** | Papel **Responsable**, Pedro, misma bahía, **Guardar asignación**. En «Actividades», mano de obra sin actividad: Pedro, `60` minutos, **Crear actividad** | Actividad pendiente de Pedro | |
| 13 | `bramirez` · **Taller → Surtido** | Busque el folio **T**, **Entregar**: cantidad `1`, técnico que recibe Pedro, **Entregar** | La línea sale de pendientes. Aquí sí sale la pieza del inventario. No se ven importes | |
| 14 | `phernandez` · **Taller → Mis trabajos** | En **T**, **Comenzar** | Corre el cronómetro; la orden pasa a «En proceso» | |
| 15 | ídem | **Pausar**, en «Por qué se pausa» escriba «Comida», **Pausar**; **Comenzar**; **Terminar**, «¿Quedó hecho el trabajo?» **Sí**, **Terminar trabajo** | La actividad termina y la línea de mano de obra queda realizada. La orden **sigue «En proceso»** | |
| 15b | `arosales` · ficha de **T** | **Terminar el trabajo** | «El trabajo quedó terminado: la orden pasó a control de calidad.» Si faltan condiciones, las enumera: anótelas | |

## Parte B: la orden **T**, de calidad a la entrega

| # | Usuario · pantalla | Qué hacer | Qué debe ver | Pasa / falla |
|---|---|---|---|---|
| 16 | `lmendez` · **Taller → Tablero** | Revise las columnas; marque y desmarque **Solo retrasadas** | Órdenes en cada etapa; las alertas traen texto. **T** está «En control de calidad» | |
| 17 | ídem · columna «En control de calidad» | Abra la orden **T** → **Control de calidad**; conteste los puntos «(obligatorio)» de la lista de calidad de la demo; en «Observaciones (opcional)», «Prueba de manejo correcta»; **Pasa** | La revisión queda registrada y la orden ofrece **Cerrar la orden** | |
| 18 | `esalinas` · ficha de **T**, pestaña **Entrega** | Lea «Condiciones de cierre» y «Qué se cobra»; **Cerrar y generar documento por …** | Todas «Cumple»; «Orden cerrada. Documento …» (anote folio y «Saldo por pagar», **S**). «Lista para entrega» | |
| 19 | `druiz` · **Caja → Mi turno** | Elija la caja, fondo inicial `500.00`, **Abrir turno** (si ya hay turno abierto, siga) | Turno abierto | |
| 20 | ídem · **Caja → Pendientes de cobro** | Busque el documento de **T** en «Folio o cliente», **Cobrar**; sin escribir importes, **Cobrar … en efectivo** (es el total exacto) | Insignia «Taller»; «Cobro registrado». El cobro no mueve inventario | |
| 21 | `esalinas` · ficha de **T**, pestaña **Entrega** | «Lectura de salida» igual o mayor que la de ingreso, «Quién recibe» (ficticio), deje las «Garantías por línea» propuestas, en «Forma de aceptación» «No firma: motivo» y escriba el motivo, **Entregar la unidad** | «Unidad entregada: pagada.»; orden «Entregada» con sus garantías | |
| 22 | ídem | **Descargar comprobante de entrega**; **Ver el expediente de la unidad** | PDF con la marca «DOCUMENTO DE PRUEBA»; la orden **T** y sus garantías en el historial | |
| 23 | `lmendez` · **Reportes** (ruta `/reportes`) | Revise el bloque **Indicadores del taller** (solo si la sesión tiene el permiso de reportes del taller) | Cuatro tarjetas: Órdenes abiertas, Órdenes terminadas, Cumplimiento de fecha prometida, Presupuestos sin respuesta. Ojo: no hay tarjeta de ingresos | |
| 24 | ídem · **Reportes**, grupo Taller: «Ingresos por mano de obra» (`/reportes/taller-7`) y luego «Ingresos por refacciones» (`/reportes/taller-8`) | Lea el total de cada reporte en el periodo que incluya el documento de **T** | Ingresos por mano de obra y por refacciones, sin impuestos; el de **T** entra en ambos. Si la lista no los muestra, entre por la ruta; si no abre el reporte o no muestra importe, anótelo como falla | |

## Cuentas para comparar

- Total presentado = total autorizado (**P**): mano de obra 850.00 más la refacción de lista, más impuestos.
- Sin anticipo, el saldo **S** es igual a **P**.
- La existencia de la refacción de **T** no cambia al autorizar (queda reservada, baja lo disponible), baja 1 al surtir y ya
  no cambia al cerrar, cobrar ni entregar.
- El saldo del documento es **S** y, tras cobrar, 0.

## Extra, si sobra tiempo

- **Cancelar línea de mano de obra:** en otra orden nueva (pasos 2 a 11 con otra unidad), **antes de crearle actividad**:
  `esalinas`, ficha de la orden, pestaña **Trabajo**, «Líneas de mano de obra» → **Cancelar línea**, escriba el
  **Motivo** y **Cancelar la línea**. Debe ver «La línea «…» quedó cancelada.» No se puede si la línea ya tiene
  actividades abiertas o terminadas (por eso no se prueba con **T**).
- **Cancelar actividad y corregir tramo:** `arosales`, pestaña **Trabajo**, «Actividades»: **Cancelar actividad**
  (solo una sin terminar) y **Corregir tramo** (pide motivo).
- **Trabajo adicional:** en el tablero abra la orden con «Trabajo adicional por autorizar» y vea su presupuesto complementario.
- **Faltante:** abra la orden «En espera de refacción»: la pestaña **Trabajo** muestra lo que falta.
- **Devolución de sobrante:** en una orden con piezas entregadas, pestaña **Trabajo** → **Devolver** (`arosales`).
- **Anticipo:** `druiz`, **Ventas → Anticipos**, con «Folio de la orden de taller (opcional)».
- **Teléfono:** abra **Mis trabajos** en 390 px de ancho.
- **Entrega con crédito (`esalinas`):** en otra orden «Lista para entrega» con saldo (la pestaña **Entrega** dice «Falta
  pago» o «Faltan …» y el botón es **Entregar con saldo**), aparecen **Ya se cobró, revisar** y **Pasar a crédito** (con
  folio si hay varios saldos). Pide cliente identificado y línea de crédito vigente; si la demo no trae línea para ese cliente, anótelo como «no probado», no lo invente.
- **Recierre (volver a cerrar):** solo si el documento de la orden se canceló en Ventas. Entonces la pestaña **Entrega**
  muestra «El documento de la orden está cancelado: primero hay que volver a cerrar.» y **Volver a cerrar** (`esalinas`).
  Si la sesión no puede cerrar, aparece «Quien puede volver a cerrar la orden es otra persona».
- **Garantías:** en la recepción y en la ficha aparece «Garantías activas» de la unidad (paso 2). En la pestaña **Entrega**,
  las garantías propuestas se dejan al entregar (paso 21).
- **Reingreso de una pieza:** en la ficha de una orden «Lista para entrega», «Entregada» o «Cancelada» con piezas
  consumidas, acción **Reingresar** (almacenista o jefe de taller, con el permiso): se abre «Reingresar una pieza»; elija la refacción, la
  entrega, la cantidad y por qué regresa, y **Reingresar**. Debe ver «Reingreso registrado: …».
- **Regresar a trabajo desde calidad:** en **Control de calidad**, **Regresar a trabajo** (con motivo y retrabajo). Si ya
  pasó la última ronda, solo puede regresarse a trabajo.
- **Listas de verificación:** quien tenga el permiso de configurar el taller, **Taller → Configuración**, sección «Listas de verificación»
  (`/taller/configuracion`): ahí están las de ingreso y calidad que usan los pasos 3b y 17.
- **Presupuesto complementario:** en una orden «Autorizada» o «En proceso» (no **T**), pestaña **Presupuesto** →
  **Presupuesto complementario**, agregue una línea y preséntela: la orden muestra «Trabajo adicional por autorizar».
- **Cobro complementario:** en una orden ya cerrada con algo consumido sin cobrar, acción **Cobro complementario**; en la
  pestaña **Entrega**, la cantidad a cobrar de cada línea, **Calcular total** y **Cobrar …** con el total (pide autorización).
- **Cancelación de la orden:** en otra orden nueva, sin trabajo empezado ni piezas entregadas (no **T**), acción **Cancelar
  la orden**; escriba el «Motivo de la cancelación» y **Cancelar la orden** (**No cancelar** sale sin cambios). Si quedan
  piezas entregadas, ofrece **Clasificar lo que no regresa**.

## Lo que no está construido o no se recorre en este guion

Revisado el 2026-12-31 (IT-1403): la lista de verificación, la cancelación y los complementarios ya existen; salieron de
aquí (la lista entra en los pasos 3b y 17; lo demás, al final de «Extra»).

- **Citas (OC-21):** siguen fuera: no hay pantalla ni ruta de citas; dependen de la pregunta N5 de SPEC-TAL-001 (OC-21),
  sin respuesta. La recepción empieza sin cita.
- **Facturar el documento del taller:** sigue fuera de este guion; se prueba con `docs/guia-prueba-facturacion.md`.

## Resultado

Anote por cada fila «pasa» o «falla», con el folio y una captura sin datos reales. Fecha, paquete (commit) y quién probó:
______
