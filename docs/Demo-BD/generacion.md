# Generación de los datos maestros DEMO (D1, IT-443)

Herramienta: `refaccionarias-platform/src/backend/herramientas-demo/LEEME.md`. Volumen: «propuesta» de SPEC-DEMO-001 §4 (decisión DEMO-D1 aceptada por omisión).

## Valores DEMO (no son datos del negocio)
| Dato | Valor |
|---|---|
| Organización / razón social / sucursal | `DEMO Organización Ficticia` / `DEMO Refaccionaria Ficticia S.A. de C.V.` / `S1` `DEMO Matriz` |
| Identificador fiscal | `XAXX010101000` (genérico; pendiente de dato) |
| Moneda, zona, precios con impuesto | MXN, America/Mexico_City, sí |
| `ven.cancelacion_dias` / `ven.devolucion_dias` | 3 / 30 (empresa) |
| `pos.tolerancia_diferencia` | 5 (sucursal) |
| `ven.almacen_venta` | `DEMO Piso` (sucursal) |
| `ven.lista_precio_por_omision` | `DEMO Lista Mostrador` (empresa) |
| IVA | 16 % |

## Qué crea (por rutas reales)
9 usuarios (1 desactivado), 4 PCs de la demo más una del generador por corrida, 2 almacenes, 12 categorías, 15 marcas, 600 productos (≥15 agotados, ≥30 bajo mínimo, 12 inactivos, 10 de alto valor), 2 listas y 1,200 precios, 4 clasificaciones, 40 clientes (3 inactivos, 8 con crédito), 8 proveedores, 2 cajas, 6 etapas de CRM, 2 motivos por tipo declarado, paquete AUT ficticio (5 marcas, 15 modelos, 60 partes, 240 aplicaciones). Formas de pago y series son las de las migraciones y de la primera configuración.

## Catálogos del SAT (IT-471, DEC-252)
Cada base DEMO generada trae los 17 catálogos del SAT (151,001 filas, versión de `instalador/catalogos/ORIGEN.md`): el generador los carga con el mismo cargador del instalador antes de volcar, y `demo.sql.gz` los incluye. El ZIP sigue en el paquete; al instalar, `cargar-catalogos-fiscales` los reconoce («ya estaban cargados») y no duplica nada. Lo fiscal sigue apagado: son solo datos de catálogo.

## Reloj y reanudación
Todo con el reloj en el día 0. Repetir `--solo-maestros` repite las claves de idempotencia (misma respuesta) y consulta antes en rutas no idempotentes; solo agrega la PC del generador de esa corrida.
