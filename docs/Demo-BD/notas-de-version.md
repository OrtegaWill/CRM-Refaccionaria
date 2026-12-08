# Notas de versión de la demostración 1.0.0-demo

Instalación de pruebas / demostración (SPEC-DEMO-001). Datos ficticios, todos con «DEMO». No se usa en operación.

| Dato | Valor |
|---|---|
| Versión | `1.0.0-demo` (paquete `instalacion-demo-1.0.0-demo-linux-x64.tar.gz`) |
| Commit de origen | `a83b5f5b3059050336e208540ebbe661b8ea6aa8` (origin/main al validar) |
| Semilla | 1 |
| Fecha de generación (fin de la historia) | 2026-12-08 (generado 2026-12-08T12:57:03Z) |
| Historial | 75 días: 2026-09-25 a 2026-12-08 |
| `huellaMigraciones` | `8cf42c12a577c5fd39303960d15457be8164b7b4eb1fba00a2ed65fdb6244c43` |
| `sha256Volcado` | `113cf05bfdc77ec075edd57eb52ed2e82c982ba7eaf5d86d347d82933607f3b8` |
| Huella del paquete (`HUELLA`) | `c7412b64566cd0b98ba4f0a3f6f11ed94909d783f9a811de7ca7532e16f2a72b` |
| Validación del generador | 0 violaciones en 121 reglas; `verificar-datos` PASA |

La huella del paquete y el volcado cambian en cada generación (identificadores y marcas de tiempo); lo reproducible es el contenido lógico (ver AC-DEMO-11 en el reporte).

## Volumen (confirmado por Ortega el 2026-12-08)
600 productos en 12 categorías (12 inactivos), 41 clientes (40 más «Público en general»), 8 proveedores, 20 prospectos, 9 usuarios (1 desactivado, 8 con contraseña temporal), 2 cajas, 2 almacenes, 2 listas de precios, 240 aplicaciones de compatibilidad ficticias y 5 marcas.
Historia: 848 ventas (69 a crédito, 37 canceladas), 38 devoluciones, 38 compras (13 con recepción parcial), 51 recepciones, 22 ajustes, 3 traspasos, 1 conteo, 150 turnos y cortes (5 con diferencia autorizada), 1132 pagos, 35 pagos a proveedor, 25 abonos, 15 oportunidades y 75 tareas de CRM.

## Qué incluye
Inventarios, compras, ventas, caja, finanzas operativas, CRM, catálogo de partes ficticio y reportes, con las autorizaciones y la bitácora del producto. Instalador de demostración que se niega ante cualquier instalación no DEMO, usuarios con contraseña temporal mostrada una sola vez y código de activación de la primera PC.

## Qué no incluye
- **Fiscal:** sin CFDI ni simulador; cero filas en `fis_comprobante` y `fis_cola` (DEMO-D2).
- **Taller:** apagado; cero filas en `tal_orden`.
- Sin franja visual DEMO en la interfaz (DEMO-D5); catálogo vehicular solo ficticio.
- La historia termina en la fecha de generación y se regenera por versión (DEMO-D3). La bitácora de CORE/SYN lleva fecha real.
- Windows: validado solo por la CI (`instalador-demo.yml`), no en esta corrida.

Reporte completo: `docs/Demo-BD/reporte-validacion.md`.
