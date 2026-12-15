# Guion de demostración de E2, taller (IT-582 parte B; unos 25 minutos)

Para que el dueño recorra en pantalla: **recibir, diagnosticar, presupuestar, autorizar, asignar, surtir, trabajar, revisar
calidad, cerrar, cobrar y entregar**. Escrito el 2026-12-13 leyendo el código de las pantallas, los permisos y el generador
de la demo; **no se recorrió en pantalla**. Si algo no coincide, anótelo: es lo que se busca. Esta demo no acepta nada por
sí sola.

> Todo es ficticio. No capture nombres, teléfonos, placas, firmas, fotografías ni contraseñas reales: el repositorio es público.

Puesto al día el 2026-12-14 contra el código de `main`; **sigue sin recorrerse en pantalla**.

**Ojo con el paquete:** el instalador **2026.12.13.1 no trae** los botones **Terminar el trabajo** ni **Cancelar línea**.
Hace falta un paquete armado después. Con el 2026.12.13.1 la orden nueva se queda en «En proceso» (paso 15): salte el
paso 15b y en la parte B use una orden del historial que ya esté en control de calidad.

## Antes (no cuenta en el tiempo)

1. **Instale la demostración** (modo 3) con `docs/Demo-BD/guia-instalacion-demo.md`. Trae el Taller encendido (IT-589) y el
   historial de taller (IT-583). Recargue la página después de instalar. Si no aparece el menú **Taller**, pare y anótelo.
2. **Active la PC** con el código que muestra el instalador y **guarde las contraseñas temporales** (se muestran una vez).
   Cada usuario la cambia en su primer acceso.
3. **Usuarios de este guion** (técnicos: `demo.mecanico1` es Pedro Hernández Cortés; `demo.mecanico2`, Javier Domínguez Reyes):

| Usuario | Rol | Pasos |
|---|---|---|
| `demo.asesor` | Asesor de servicio | recibe, presupuesta, registra la autorización, cierra, entrega |
| `demo.jefetaller` | Jefe de taller | asigna, diagnostica, crea la actividad, termina el trabajo |
| `demo.almacenista` | Almacenista | surte |
| `demo.mecanico1` | Mecánico | trabaja |
| `demo.gerente` | Gerente de sucursal | tablero, control de calidad |
| `demo.cajero1` | Cajero | cobra |

Para cambiar de usuario: **Cerrar sesión** y entre con el siguiente. Las órdenes del historial tienen fechas pasadas: es
normal verlas «Retrasada».

## Parte A: una orden nueva, hasta control de calidad

La unidad de ejemplo es la placa `32-AK-4D` (generada, con historial y sin orden abierta en la demo de 75 días).

| # | Usuario · pantalla | Qué hacer | Qué debe ver | Pasa / falla |
|---|---|---|---|---|
| 1 | `demo.asesor` · **Taller → Órdenes** | En «Buscar orden» escriba `32-AK-4D` | Órdenes anteriores de la unidad. Anote el **cliente** | |
| 2 | ídem · **Taller → Recibir unidad**, «Cliente y unidad» | Busque el cliente anotado, **Elegir**, unidad `32-AK-4D`; **Ver el expediente de la unidad**; **Siguiente** | Historial y garantías de la unidad, sin perder lo capturado. Si avisa de una orden abierta al final, use **Abrir otra orden** | |
| 3 | ídem · «Motivo y síntomas» y «Ficha de la unidad» | Motivo «Ruido al frenar»; lectura de uso `900000`, combustible 1/2, fecha prometida de mañana (`AAAA-MM-DD`); **Siguiente** | Si la lectura es menor que la última, pide una nota | |
| 4 | ídem · «Pertenencias y daños», «Revisar y abrir» | Tipo «Daño», descripción «Raspón en defensa», **Agregar**, **Siguiente**, **Abrir orden** | Nace el folio (anótelo: **T**) | |
| 5 | ídem · «Fotografías», «Firma o motivo» | **Continuar a la firma**; «No firma: motivo», escriba «Demostración», **Continuar sin firma**; **Terminar y ver la orden** | Comprobante «DOCUMENTO DE PRUEBA»; ficha de la orden en «Recibida» | |
| 6 | `demo.jefetaller` · **Taller → Órdenes** → **T** → **Asignar** | Papel **Diagnóstico**, técnico Pedro, «Bahía 1 · Frenos», **Guardar asignación**, **Cerrar** | La orden pasa a «En diagnóstico» | |
| 7 | ídem · pestaña **Diagnóstico** | **Agregar hallazgo**: «Balatas gastadas», gravedad Media, clase Necesario, **Guardar hallazgo** | Hallazgo 1 en la lista | |
| 8 | `demo.asesor` · ficha de **T**, pestaña **Presupuesto** | **Crear presupuesto**; **Agregar línea** tipo Mano de obra, buscar `MO-FRENOS`, cantidad `1`, hallazgo 1, **Agregar al presupuesto** | Precio de lista 850.00; subtotal, impuestos y total | |
| 9 | ídem | **Agregar línea** tipo Refacción: busque `filtro`, elija una con existencia, cantidad `1`, **Agregar al presupuesto** | La línea dice «Disponible: …» sin «Faltan». Si dice «Faltan», **Retirar** y elija otra | |
| 10 | ídem | **Presentar al cliente por …** (anote el total: **P**) | La orden pasa a «Presupuestada» | |
| 11 | ídem · **Autorización del cliente** | «Autoriza» en las dos líneas; nombre ficticio, medio **Teléfono**, «Nota de lo conversado»; **Registrar la decisión del cliente**, **Cerrar** | «Autorizada»; total autorizado = **P**; la refacción queda reservada 1, por surtir 1. No sale inventario todavía | |
| 12 | `demo.jefetaller` · ficha de **T** → **Asignar** | Papel **Responsable**, Pedro, misma bahía, **Guardar asignación**. En «Actividades», mano de obra sin actividad: Pedro, `60` minutos, **Crear actividad** | Actividad pendiente de Pedro | |
| 13 | `demo.almacenista` · **Taller → Surtido** | Busque el folio **T**, **Entregar**: cantidad `1`, técnico que recibe Pedro, **Entregar** | La línea sale de pendientes. Aquí sí sale la pieza del inventario. No se ven importes | |
| 14 | `demo.mecanico1` · **Taller → Mis trabajos** | En **T**, **Comenzar** | Corre el cronómetro; la orden pasa a «En proceso» | |
| 15 | ídem | **Pausar** con motivo «Comida», **Pausar**; **Comenzar**; **Terminar**, «¿Quedó hecho el trabajo?» **Sí**, **Terminar trabajo** | La actividad termina y la línea de mano de obra queda realizada. La orden **sigue «En proceso»** | |
| 15b | `demo.jefetaller` · ficha de **T** | **Terminar el trabajo** | «El trabajo quedó terminado: la orden pasó a control de calidad.» Si faltan condiciones, las enumera: anótelas | |

## Parte B: la orden **T**, de calidad a la entrega

| # | Usuario · pantalla | Qué hacer | Qué debe ver | Pasa / falla |
|---|---|---|---|---|
| 16 | `demo.gerente` · **Taller → Tablero** | Revise las columnas; marque y desmarque **Solo retrasadas** | Órdenes en cada etapa; las alertas traen texto. **T** está «En control de calidad» | |
| 17 | ídem · columna «En control de calidad» | Abra la orden **T** → **Control de calidad**; observaciones «Prueba de manejo correcta», **Pasa** | La revisión queda registrada y la orden ofrece **Cerrar la orden** | |
| 18 | `demo.asesor` · ficha de **T**, pestaña **Entrega** | Lea «Condiciones de cierre» y «Qué se cobra»; **Cerrar y generar documento por …** | Todas «Cumple»; «Orden cerrada. Documento …» (anote folio y «Saldo por pagar», **S**). «Lista para entrega» | |
| 19 | `demo.cajero1` · **Caja → Mi turno** | Elija la caja, fondo inicial `500.00`, **Abrir turno** (si ya hay turno abierto, siga) | Turno abierto | |
| 20 | ídem · **Caja → Pendientes de cobro** | Busque el documento de **T** en «Folio o cliente», **Cobrar**; sin escribir importes, **Cobrar … en efectivo** (es el total exacto) | Insignia «Taller»; «Cobro registrado». El cobro no mueve inventario | |
| 21 | `demo.asesor` · ficha de **T**, pestaña **Entrega** | Lectura de salida igual o mayor que la de ingreso, quién recibe (ficticio), deje las garantías propuestas, «No firma: motivo», **Entregar la unidad** | «Unidad entregada», pagada; orden «Entregada» con sus garantías | |
| 22 | ídem | **Descargar comprobante de entrega**; **Ver el expediente de la unidad** | PDF de prueba; la orden **T** y sus garantías en el historial | |

## Cuentas para comparar

- Total presentado = total autorizado (**P**): mano de obra 850.00 más la refacción de lista, más impuestos.
- Sin anticipo, el saldo **S** es igual a **P**.
- La existencia de la refacción de **T** no cambia al autorizar (queda reservada, baja lo disponible), baja 1 al surtir y ya
  no cambia al cerrar, cobrar ni entregar.
- El saldo del documento es **S** y, tras cobrar, 0.

## Extra, si sobra tiempo

- **Cancelar línea de mano de obra:** en otra orden nueva (pasos 2 a 11 con otra unidad), **antes de crearle actividad**:
  `demo.asesor`, ficha de la orden, pestaña **Trabajo**, «Líneas de mano de obra» → **Cancelar línea**, escriba el
  **Motivo** y **Cancelar la línea**. Debe ver «La línea «…» quedó cancelada.» No se puede si la línea ya tiene
  actividades abiertas o terminadas (por eso no se prueba con **T**).
- **Cancelar actividad y corregir tramo:** `demo.jefetaller`, pestaña **Trabajo**, «Actividades»: **Cancelar actividad**
  (solo una sin terminar) y **Corregir tramo** (pide motivo).
- **Trabajo adicional:** en el tablero abra la orden con «Trabajo adicional por autorizar» y vea su presupuesto complementario.
- **Faltante:** abra la orden «En espera de refacción»: la pestaña **Trabajo** muestra lo que falta.
- **Devolución de sobrante:** en una orden con piezas entregadas, pestaña **Trabajo** → **Devolver** (`demo.jefetaller`).
- **Anticipo:** `demo.cajero1`, **Ventas → Anticipos**, con «Folio de la orden de taller (opcional)».
- **Teléfono:** abra **Mis trabajos** en 390 px de ancho.

## Lo que no está construido o no muestra esta demo

- **Citas (OC-21):** no están; esperan al cliente. La recepción empieza sin cita.
- **Lista de verificación de recepción:** la demo no trae ninguna, por eso el asistente salta ese paso (se configura en
  **Taller → Configuración**).
- **Facturar el documento del taller:** fuera de este guion (`docs/guia-prueba-facturacion.md`).
- Cancelación de orden, complementario completo, garantía no cobrada, regreso a trabajo desde calidad, reingreso de una
  pieza y atender una recomendación de otra orden: existen, no se recorren aquí.

## Resultado

Anote por cada fila «pasa» o «falla», con el folio y una captura sin datos reales. Fecha, paquete (commit) y quién probó:
______
