# Auditoría por lectura de pantallas: venta, caja, crédito y compras (2026-12-05)

Sobre `main`, sin compilar ni ejecutar. Rutas desde `refaccionarias-platform/src/frontend/aplicacion/src/app/`.
Excluido: `regla-formulario` (PR 167) e IT-294 («En espera», versión del abono).
No es una auditoría exhaustiva: los paneles de devolución, cancelación, anticipos, abono, reversa y cobro no se releyeron completos.

## Grupo A: `ventas/venta-mostrador.ts` y sus spec (en cola: archivo reservado por IT-294)

### A1. Alta. «Cotización guardada» cuando el servidor dice que existe con otro contenido; se borra el ticket
- **Dónde:** `ventas/venta-mostrador.ts:1410-1415`.
- **Regla:** SPEC-VEN-002 (409 `ven.cotizacion.ya_creada` para un `cotizacionId` ya existente); servidor `Ventas.Dominio/ErroresVentas.cs:150-151`: «Esa cotización ya existe con otro contenido».
- **Escenario:** «Guardar cotización», se pierde la respuesta (el servidor sí guardó). Se agrega o cambia una línea y se guarda otra vez: cuerpo distinto, clave nueva, mismo `cotizacionNuevaId`. Llega el 409; la pantalla lo trata como éxito, notifica «Cotización guardada» y vacía el ticket. La cotización guardada no tiene el cambio y la captura se perdió.
- **Corrección mínima:** con `ya_creada` no llamar a `alGuardarCotizacion`; conservar el ticket y decir que el folio recibido quedó guardado con el contenido anterior, para abrirlo y corregirlo. Prueba: respuesta perdida, cambio de línea, segundo guardado.

### A2. Media. Guardar cotización admite doble envío y captura durante el envío
- **Dónde:** `ventas/venta-mostrador.ts:1360-1370` (la condición no mira un envío en curso) y `1372-1429`.
- **Regla:** regla dura 11; diseno-interfaz §7 (atajo `Alt+G`).
- **Escenario 1:** doble clic o `Alt+G` repetido con red lenta: dos POST simultáneos; el segundo puede responder error (en proceso o ya creada) sobre el ticket nuevo, o repetir el vaciado.
- **Escenario 2:** mientras responde, el lector agrega un producto (o se pulsa `F9`); al llegar el éxito, `empezarTicketNuevo()` borra esa línea, que no está en la cotización.
- **Corrección mínima:** señal `guardandoCotizacion` incluida en `puedeGuardarCotizacion`, y ticket congelado (agregar y cobrar) hasta la respuesta.

## Grupo B: `ventas/dialogos-venta.ts` y spec

### B1. Media. Enter en «Buscar cliente» puede elegir un cliente de una búsqueda anterior
- **Dónde:** `ventas/dialogos-venta.ts:117-121` junto con `92-115`.
- **Regla:** diseno-interfaz §5 y §7 (Enter actúa sobre el primer resultado de lo buscado).
- **Escenario:** hay resultados de «Ju». Se completa «Juan P» y Enter; antes de la respuesta se sigue escribiendo o se repite Enter. La primera llamada a `buscar` sale por `mio !== this.numero` sin tocar `resultados`, y `elegirPrimero` toma el primero de la lista de «Ju» y cierra el diálogo con ese cliente.
- **Corrección mínima:** que `buscar` devuelva los datos que pintó (o `null` si quedó atrasada) y `elegirPrimero` elija solo de ese retorno, como `DialogoDePrecio.pedir` en `venta-mostrador-precio.ts`.

## Grupo C: `compras/compra-formulario.ts` y spec

### C1. Media. Doble «Agregar» duplica el producto
- **Dónde:** `compras/compra-formulario.ts:364-372`: se comprueba el duplicado antes de `await this.conceptos.etiqueta(id)` (petición al catálogo si la etiqueta no está en memoria, `inventarios/conceptos.servicio.ts:13-21`).
- **Regla:** la propia de la pantalla, «Un producto aparece dos veces en la compra».
- **Escenario:** doble clic en «Agregar» con la etiqueta sin cargar: ambas pasan la comprobación y quedan dos líneas del mismo producto. «Registrar» pulsado durante la espera envía la compra sin la línea que se está agregando.
- **Corrección mínima:** señal `agregando` que bloquee «Agregar» y «Registrar» (o repetir la comprobación después del `await`).

### C2. Baja. «Ya estaba registrada» sin poder leer la compra no dice nada
- **Dónde:** `compras/compra-formulario.ts:482-485`.
- **Regla:** recuperación tras respuesta perdida (IT-038, criterio 2); `consultar()` del mismo archivo sí avisa y cierra.
- **Escenario:** el reintento responde 409 ya registrada y el GET falla: el panel queda con la captura, sin aviso ni error.
- **Corrección mínima:** el mismo `else` de `consultar()`: notificar «La compra quedó registrada» y cerrar.

## Grupo D: `ventas/turno-dialogos.ts` y spec

### D1. Baja. Arqueo corregido tras respuesta perdida queda trabado
- **Dónde:** `ventas/turno-dialogos.ts:484` y `504-514`; servidor `Caja.Aplicacion/Cortes.cs:154-156`.
- **Regla:** SPEC-POS-001, el arqueo se puede repetir (FR-POS-007).
- **Escenario:** el arqueo se guarda pero se pierde la respuesta; se corrige un importe y se reenvía: mismo `arqueoId`, 409 `pos.arqueo.ya_registrado`. El identificador no se renueva, así que todo envío siguiente del diálogo falla; no dice que el conteo anterior quedó y el corregido no.
- **Corrección mínima:** ante ese código, decir que el arqueo anterior quedó guardado y el cambio no, y generar `arqueoId` nuevo (conservando la captura) para que un segundo envío registre el corregido.

## Grupo E: `credito/estado-cuenta.ts` y spec

### E1. Baja. El estado de cuenta de otro cliente queda (o llega) bajo el selector nuevo
- **Dónde:** `credito/estado-cuenta.ts:214` y `229-247`: cambiar `clienteId` no limpia `estado` ni avanza `numero`.
- **Regla:** respuesta atrasada no se aplica a otro filtro (criterio de `ResumenVigente`, IT-162).
- **Escenario:** consultar al cliente A y, antes de la respuesta, elegir B: se pinta e imprime A con B en el selector (el nombre de A sí aparece en el resumen).
- **Corrección mínima:** al cambiar cliente o fechas, `++numero`, `estado.set(null)`, `cargando.set(false)`.

## Reparto
Carpetas y archivos disjuntos: A (esperar a IT-294), B, C, D y E se pueden repartir por separado; B, C, D y E pueden salir ya si sus archivos están libres.
