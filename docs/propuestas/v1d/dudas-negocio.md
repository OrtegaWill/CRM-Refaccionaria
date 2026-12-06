# Dudas de negocio — Bloque V1-d (BORRADOR)

Para el dueño del producto (DEC-237, lote del 9 u 11 de diciembre). Cada duda trae opciones, una recomendación y su fuente. Ninguna está decidida: los borradores siguen la recomendación y la marcan con su número. Los valores concretos (días, rangos, umbrales, montos) los da el negocio; aquí no se inventa ninguno. **(diseño)** cambia contratos o tablas y debe contestarse antes de aprobar; **(dato)** solo fija configuración y puede llegar después.

## A. Reportes de V1 (SPEC-REP-002-borrador)

| Id | Duda | Opciones | Recomendación | Fuente |
|---|---|---|---|---|
| DN-R-01 (diseño) | ¿El consolidado se calcula en el central (con eventos) o la sucursal consulta a las demás? | A) Central. B) Sucursal a sucursal. | **A**: la sucursal puede no tener internet y BR-REP-001 exige la antigüedad por sucursal | FR-REP-009; SPEC-SYN-003 §7.2 |
| DN-R-02 (dato) | ¿Qué rangos de días usa la antigüedad de cartera y de por pagar? | Valor del negocio | Sin rangos, el reporte no corre (no se inventan) | FR-FIN-005; DEC-194 |
| DN-R-03 (diseño) | ¿Qué roles ven compras, por pagar y CRM? | A) Como `rep.inventario` y `rep.caja`. B) Matriz nueva. | **A** como punto de partida; el negocio ajusta | `permisos.md` |
| DN-R-04 (diseño) | Los indicadores 3 a 6 miden en «horas hábiles»: ¿cuál es el calendario laboral del taller (días, horario, festivos)? | Dato por sucursal | Sin calendario, esos indicadores no se calculan | `06-modules/taller/README.md` §8 |
| DN-R-05 (dato) | ¿Cuándo se cuenta el costo de mano de obra en la rentabilidad por orden? | A) Nunca en V1. B) Cuando existan reglas por técnico. | **A**: el README del taller ya lo difiere | Indicador 9 |
| DN-R-06 (dato) | «Clientes sin compra en N días»: ¿qué N usa el negocio y es igual para todos los clientes? | N libre al consultar / N fijo | **N libre**, sin valor por omisión | FR-CRM-014 |
| DN-R-07 (dato) | ¿Hay metas por sucursal para el comparativo? | A) No, solo comparar. B) Metas por periodo. | **A**; las metas son otra especificación | FR-REP-009 |
| DN-R-08 (dato) | Tablero ejecutivo: ¿qué tarjetas ve cada rol y desde qué umbral hay alerta? | Valor del negocio | Sin umbral, sin color de alerta | FR-REP-011 (PROPUESTO) |
| DN-R-09 (dato) | ¿Se necesita envío programado de reportes por correo? | A) No en V1. B) Sí | **A**: el correo se difirió (DEC-194) y evita secretos de correo | SPEC-COM-002 DN-06 |
| DN-R-10 (dato) | ¿Cuántos días máximo admite un consolidado en línea? | Valor del negocio | Parámetro `rep.consolidado.dias_maximos`; pasado el límite, en segundo plano | SPEC-REP-001 §8 |

## B. Traspasos y existencia en red (SPEC-INV-traspasos-borrador)

| Id | Duda | Opciones | Recomendación | Fuente |
|---|---|---|---|---|
| DN-I-01 (diseño) | ¿Los traspasos son solo entre sucursales de la misma empresa, o también entre empresas del mismo dueño? | A) Misma empresa. B) También entre empresas (sería venta y compra internas, con efectos fiscales). | **A**: BR-CORE-001 aísla por empresa; B es otra especificación y toca FIS | BR-CORE-001; regla dura 4 |
| DN-I-02 (diseño) | ¿Quién inicia el movimiento? | A) El destino solicita y el origen decide. B) El origen empuja sin solicitud. C) Ambos. | **C con A como camino normal**: la solicitud es opcional (`solicitudId` nulo) | FR-INV-013, FR-COM-009 |
| DN-I-03 (diseño) | Entre la autorización y el envío, ¿se aparta la mercancía en el origen? | A) No (como hoy). B) Sí, con reserva que vence a N horas. | **A**: una reserva no es una salida (BR-INV-004) y SPEC-INV-002 T6 ya lo dejó así; B requiere vigencia del negocio | SPEC-INV-002 T6 |
| DN-I-04 (diseño) | Si llega menos o dañado, ¿quién absorbe la pérdida: el origen, el destino o un transportista? | A) El destino la registra y el origen autoriza el ajuste. B) Se reparte por política. C) Siempre el origen. | **A** para V1; el reparto de responsabilidad entre sucursales es política del negocio | SPEC-INV-002 §5.1 (ajuste al cerrar); T7 |
| DN-I-05 (diseño) | ¿Puede el destino recibir mercancía que su servidor aún no conoce (sin internet)? | A) No: espera el evento. B) Recepción a ciegas por folio de origen, que se concilia después. | **A** al inicio (más simple y sin duplicados); B si el negocio opera con internet inestable | BR-SYN-004; SPEC-SYN-002 §8.10 |
| DN-I-06 (dato) | ¿Desde cuántos minutos u horas se considera «atrasada» la existencia de otra sucursal? | Valor del negocio | Parámetro `inv.red.minutos_atraso`; siempre se muestra la fecha | NFR-SIN-03; SPEC-SYN-003 §7.4 |
| DN-I-07 (diseño) | ¿El vendedor ve la cantidad exacta de otras sucursales o solo «hay / no hay»? | A) Cantidad exacta. B) Hay / no hay. C) Por rol. | **C**: cantidad para gerente y almacén; «hay / no hay» para mostrador, hasta que el negocio decida | `permisos.md` (`inv.existencia.consultar`) |
| DN-I-08 (dato) | ¿Cuánto tarda un traspaso entre cada par de sucursales y cuál es la sucursal más cercana? | Dato por par | Sin dato no se muestra ni se promete (BR-AUT-006) | FR-INV-016 |
| DN-I-09 (diseño) | Costo del traspaso: el flete u otros gastos, ¿se suman al costo del producto en el destino? | A) No en V1: entra al costo de envío del origen. B) Sí, como costo adicional. | **A**: los costos adicionales de compra (FR-COM-005) ya son otra pieza | BR-INV-008; FR-COM-005 |
| DN-I-10 (diseño) | Productos cuyo código o catálogo es solo local en una sucursal («por revisar»): ¿se pueden traspasar? | A) No hasta que el central los adopte. B) Sí. | **A**: sin concepto único en la empresa no hay línea de traspaso | SPEC-SYN-002 §5 (alta urgente, N2) |
| DN-I-11 (dato) | Límite de autorización de un traspaso por rol (monto o cantidad) | Valor del negocio | Sin límite capturado, todo traspaso pide autorización (no se inventa) | BR-CORE-004; SPEC-INV-002 N1 |
| DN-I-12 (dato) | ¿Hay más de un almacén por sucursal en el cliente de validación? | Sí / No | Dato del cliente (fuera del repositorio); no cambia este borrador | SPEC-INV-002 §12 punto 2 |

## Pendiente para el texto de aceptación

Cuando Ortega responda, el coordinador ajusta los borradores a las respuestas, los pasa a «En revisión» y registra la aprobación en el registro de decisiones. Estos borradores no se programan antes (regla dura 1).
