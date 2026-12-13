# Propuesta: datos de demostración realistas

Fecha: 2026-12-13. Estado: propuesta, sin aprobar. Complementa SPEC-DEMO-001 y DEC-269.

## Problema
El generador nombra todo como «DEMO Marca A», «DEMO-0001» o «DEMO parte ficticia 20». Sirve para probar, pero no para
enseñar el sistema.

## Límites que no cambian
- El repositorio es público y los paquetes que arma la CI se pueden descargar: ahí no entra ningún dato real del cliente.
- Sin RFC, teléfonos ni correos de personas reales.
- Sin marcas, números de parte de fabricante ni compatibilidades reales inventadas: parecerían información verdadera.

## Opciones
| | A. Ficticio realista | B. Catálogo real del cliente |
|---|---|---|
| Descripciones | Piezas reales de vehículo pesado, con medidas verosímiles; marcas y números inventados | Las del archivo del cliente |
| Clientes y proveedores | Nombres verosímiles inventados | Inventados (los reales no se usan) |
| Dónde vive | En el repositorio | Archivo local fuera del repositorio |
| Instalador | El de la CI | Uno generado en la Mac, solo para ese cliente |
| Depende de | Nada | Que entregues el archivo y su autorización |

**Recomendación:** A como base, y B opcional encima: si al generar existe el archivo, se usan sus productos; si no, los de A.

## Contenido de A
- **Catálogo:** 400 a 800 productos por familia (frenos, filtros, suspensión, transmisión, motor, eléctrico, lubricantes),
  con descripción como se escribe en mostrador, unidad, ubicación y precios verosímiles marcados como inventados.
- **Terceros:** transportistas, talleres, constructoras y particulares; proveedores mayoristas; contactos y direcciones
  inventados, correos `@example.com` y RFC genéricos de prueba.
- **Personal:** nombres de persona para vendedores, cajeros y técnicos.
- **Historia:** varios meses de compras, ventas, cotizaciones, devoluciones y cortes, con días fuertes, productos de
  alta y baja rotación, crédito y abonos vencidos.
- **Taller:** fallas y trabajos verosímiles («ruido al frenar», «cambio de balatas delanteras»), unidades por tipo y placas
  con formato inventado.

## Para no confundir la demo con la operación
Sin «DEMO» en cada nombre, conviene una franja «DEMOSTRACIÓN» en pantalla y en los impresos. La especificación hoy dice
que no hay franja: habría que cambiarlo (toca pantallas).

## Cómo se regenera
Con un solo comando (`instalador/demo/regenerar-demo.sh`): misma semilla y misma fecha dan los mismos datos. Los nombres
salen de listas en archivos aparte, que se editan sin tocar el código. Una comprobación falla si aparece «DEMO» en un
nombre o descripción, o si no cuadran existencia, caja y saldos.

## Trabajo
Una ficha después de IT-583 (mismo generador), 1 a 2 días (estimado). La franja en pantalla, otra ficha pequeña.

## Decisiones
1. ¿A sola, o A con catálogo del cliente opcional?
2. ¿Franja «DEMOSTRACIÓN»?
3. ¿Entra en el instalador que se genere al completar el taller, o en el siguiente?
