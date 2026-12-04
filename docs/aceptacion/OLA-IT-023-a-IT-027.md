# Ola IT-023 a IT-027 — Reporte del aprobador

- **Fecha:** 2026-12-02. **Versión:** `15522cc`.
- **Veredicto: APROBADA CON CONDICIONES.** Nada se revierte. TER y CAT no se dan por completos para E1 hasta cerrar C1 a C6.
- **Aceptación de Ortega:** pendiente. Conviene pedirla cuando se integren IT-028 e IT-029.

| Iteración | Veredicto |
|---|---|
| IT-023 Maestros, servidor | Con condiciones: C6 |
| IT-024 Maestros, pantallas | Con condiciones: C1, C2, C3, C5 y C6 |
| IT-025 Respaldo | Aprobada |
| IT-026 Límite por tipo de PC | Con condiciones: C4 |
| IT-027 Restauración segura | Aprobada |

## Comprobado en la demo

Paquete Release, en producción, con HTTPS, MySQL 8.4 y un navegador sin ventana: primera configuración y activación de la PC; clientes; catálogo y precios; precio bajo el costo con otra persona; cambio masivo de 6,002 precios (simula en 2 s y aplica en 7 s); importación de 6,000 filas en unos 30 s; costo oculto sin permiso; tipos de PC; alta de cliente y de concepto solo con teclado. **Se restauró un respaldo en otro equipo en 20 s, y dos PCs ya activadas entraron sin reactivarse.**

## Condiciones

| # | Gravedad | Qué pasa | Dónde se cierra |
|---|---|---|---|
| C1 | Alta | En una instalación nueva no se puede registrar ninguna unidad: no hay pantalla de tipos de unidad ni de clasificaciones | IT-029 |
| C2 | Alta | «Esperar a otra persona» no termina: la autorización aprobada nunca se usa | IT-028 e IT-029 |
| C3 | Alta | La lista de precios no dice de qué producto es cada precio | IT-029 |
| C4 | Media | Una PC que no admite un módulo lo muestra en el menú y después da un mensaje equivocado | IT-028 e IT-029 |
| C5 | Media | La importación pide una plantilla que no ofrece, y rechaza el CSV que guarda Excel | IT-028 e IT-029 |
| C6 | Media | Marcado para E1 sin construir: documentos del tercero, imágenes, y las pantallas de impuestos, margen mínimo y equivalencias | IT-028 e IT-029 |

## No comprobado

systemd real, el disparo a las 02:00, el reinicio del equipo, Windows, el MySQL que pone el instalador, la restauración con adjuntos y AC-TER-01 en pantalla.

## Decide Ortega

1. Si la PC de Taller ve clientes y catálogo, y confirmar DEC-124.
2. Los tipos de unidad y las clasificaciones reales del negocio.
3. Si basta CSV para importar o se necesita el archivo de Excel directo.
4. El disco del respaldo y quién guarda la clave de recuperación.

## Cierre de condiciones (2026-12-02, `fc5c51a`)

**C1 a C6 cerradas** con IT-028 e IT-029. El aprobador recomienda dar el paquete a Ortega para su ensayo. La guía está en `docs/guia-instalacion-windows.md`.

| # | Gravedad | Hallazgo nuevo |
|---|---|---|
| H1 | Alta para uso real | Quien autoriza no ve qué producto, lista ni importe aprueba, y en la bandeja puede aprobar sin motivo |
| H2 | Media | A 1366×768 se corta la hora del precio |
| H3 | Media | Pulsar en el menú la sección donde ya se está deja la pantalla vacía |
| H4 | Media | Con la aplicación abierta durante una actualización, hay pantallas que no abren hasta pulsar F5 |
| H5 | Baja | Mensajes que culpan al usuario cuando es por la PC |
| H6 | Baja | Si vence el código de la primera PC, repetir con el mismo nombre falla |
| H7 | Baja | Importación sin avance, unidades de medida sin pista, «Administración» cortada e historial con nombres internos |

Se corrigen en IT-034 (servidor) y en la siguiente iteración de pantallas. **La aceptación de la ola es de Ortega,** después de probarla en su PC.

## Aceptación del dueño del producto (DEC-203, 2026-12-04)

«Acepto las olas (D-09)». Las condiciones abiertas de esta acta siguen abiertas. La aceptación del representante del cliente sigue pendiente.
