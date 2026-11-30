# ADR-002: Un solo stack y un solo código para sucursal y central

- **Estado**: Aceptado el 2026-11-30 por el dueño del producto, que también actúa como responsable técnico (DEC-059)
- **Fecha**: 2026-11-29
- **Origen**: DEC-037 (confirmado, DEC-058); C-01

## Contexto

D-01 da por acordado un portal central en Laravel; D-15 solo menciona ASP.NET Core y Angular. Mantener dos lenguajes obliga a escribir dos veces las reglas de negocio y los modelos.

## Decisión

Los servicios centrales son el mismo código en ASP.NET Core y Angular, arrancado en modo central: mismos módulos y mismo esquema, con la bandeja de entrada activa y con los datos de varias sucursales y organizaciones.

## Alternativas consideradas

| Alternativa | Por qué no |
|---|---|
| Laravel para el portal | Hospedaje más barato; duplica reglas, modelos y pruebas, y exige dos perfiles de programador. |
| Central como producto distinto en el mismo lenguaje | Evita el segundo lenguaje pero duplica el modelo. |

## Consecuencias

- Una sola implementación de cada regla.
- El central necesita hospedaje capaz de ejecutar ASP.NET Core y MySQL; es más caro que un hospedaje compartido.
- Si existe un compromiso comercial con Laravel, esta decisión debe revisarse con el dueño del producto antes de aceptarse.
