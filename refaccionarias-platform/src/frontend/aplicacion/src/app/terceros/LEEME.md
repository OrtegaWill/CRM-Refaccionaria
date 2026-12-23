# Pantallas de terceros (SPEC-TER-001)

- Lista, ficha por pestañas, alta y edición, contactos, direcciones, condiciones, historial, unidades y clasificaciones.
- La ficha ofrece además CRM (bandera `crm`) y «Datos fiscales» (IT-148: bandera `fis`, `fis.factura.emitir`, módulo admitido en la PC, rol cliente y no público en general), con el formulario de `app/fiscal`. TER no guarda ni lee datos fiscales del receptor.
- Unidades: otros módulos agregan secciones con `SECCIONES_DE_UNIDAD`, sin que TER los conozca.
- Importación de clientes y proveedores (IT-203; §14): ruta `/clientes/importacion` (IT-228) y entrada desde la lista, ambas con `ter.tercero.importar`. Vista en `importacion-terceros.ts`; estado en `importacion-terceros.estado.ts` (raíz: cambiar de subsección conserva archivo, simulación y envío congelado; se borra al terminar la sesión; las consultas de avance paran fuera de la vista). Usa `POST/GET /ter/importaciones`, `/plantilla` y `/{id}`. Trampas: aplicar exige la `huella` de la simulación; sin respuesta, solo se repite el mismo envío (misma clave e `id`); `errores` y `advertencias` comparten `pagina`; la lista de cargas no los trae.
- Historial: la sección con `soloLectura` (módulo deshabilitado, D-12) se muestra y lo dice.
- Condiciones (IT-315): si falla la lectura hay «Reintentar»; ante 409 `core.version_obsoleta` se relee, se conserva lo escrito, lo no tocado toma lo nuevo y se avisa lo que la otra persona cambió. Nada se reenvía solo. Un campo nuevo se agrega también a `campos`.

## Marca «exige unidad en cada venta» (IT-612, SPEC-VEN-004)

`ficha-condiciones.ts`: casilla del bloque de cliente (`cliente.exigeUnidad`). Solo viaja si la persona la cambió: omitida, el servidor la conserva (IT-598 D2). En el 409 se trata como un campo más (valor `'si'` o `null`).

## Consumos por unidad (IT-620, SPEC-VEN-004 §5)

`consumos-por-unidad.ts`, ruta `/clientes/consumos`: permiso `rep.ventas.consultar` (`PERMISO_CONSUMOS`, el del servidor; IT-608 D2) y bandera `venPos`. Usa `GET /ven/consumos-por-unidad` (`VentasServicio.consultarConsumosPorUnidad`), `GET /ter/terceros?rol=cliente` y `GET /ter/unidades?clienteId&estado=activa` y `&estado=baja` (sin estado el servidor da solo activas; se unen, D2). Lista con `ListaInv`.

- Cliente, desde y hasta obligatorios (`AAAA-MM-DD`, `hasta` >= `desde`): sin ellos no se pide y se dice qué falta.
- Totales (documentos, importe) los da el servidor por todo el filtro; solo se toman de la respuesta más reciente y se borran al cambiar un filtro. Sin total de saldos ni costo. `saldoACredito` nulo se muestra vacío.
- Cambiar de cliente vacía unidad, totales y filas. Unidad de otro propietario: no sale en el selector; sus documentos sí, sin filtro (D3). Sin `ter.tercero.consultar` se dice qué permiso falta (D4).

## Cambio de propietario (IT-633, SPEC-TER-001 §6.4)

`cambio-propietario.ts`, desde Unidades en unidades activas con `ter.unidad.administrar`; buscar al cliente pide además `ter.tercero.consultar`. `POST /ter/unidades/{id}/cambiar-propietario` con `{ nuevoPropietarioId, motivo?, version }` e `Idempotency-Key`. Confirma con ambos nombres; sin respuesta se reintenta el mismo envío congelado; en 409 `core.version_obsoleta` relee la unidad y no reenvía. No toca órdenes ni documentos anteriores.

Lista de unidades (`unidades.ts`, IT-809): `conservarFilas` deja las filas en pantalla solo al releer la misma consulta (página, tamaño, texto y estado); cualquier cambio en ellos las quita, y el foco vuelve al botón de la fila.
