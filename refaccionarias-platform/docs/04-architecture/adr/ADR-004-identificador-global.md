# ADR-004: Identificador global como llave primaria

- **Estado**: Aceptado el 2026-11-30 por el dueño del producto, que también actúa como responsable técnico (DEC-059)
- **Fecha**: 2026-11-29
- **Origen**: BR-CORE-007; DEC-006

## Contexto

Cada operación debe tener un identificador único entre sucursales para sincronizar sin colisiones. Si la llave primaria fuera un consecutivo local, el central tendría que traducir llaves.

## Decisión

Toda entidad de negocio usa como llave primaria un identificador universal ordenable por tiempo (UUID versión 7), generado por la aplicación y guardado en 16 bytes. El folio legible es un dato aparte, por serie. Los catálogos pequeños y estables pueden usar una clave corta legible.

## Alternativas consideradas

| Alternativa | Por qué no |
|---|---|
| Consecutivo local más identificador global secundario | Llaves más compactas; obliga a traducir referencias al sincronizar y a mantener dos identidades. |
| Identificador aleatorio no ordenable | Fragmenta los índices y degrada las inserciones. |

## Consecuencias

- Las referencias entre entidades son iguales en la sucursal y en el central.
- La terminal puede generar identificadores antes de enviar, lo que simplifica la idempotencia.
- Las llaves ocupan más que un entero; aceptable para el volumen previsto.
- Los identificadores no son legibles: toda pantalla muestra folios o códigos.
