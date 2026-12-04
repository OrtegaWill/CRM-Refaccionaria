# Revisión en paquete de IT-172 e IT-173 (DEC-107), ciclo 1 de 2

Revisor, 2026-12-04. HEAD revisado: `69b7d275`. Solo lectura por encargo: no se compiló ni se corrieron pruebas ni mutaciones.

## IT-172: PASA

- Reserva: `d499e054..fc12a7ef` toca solo la prueba de volumen y la ficha.
- Criterios: la prueba solo corre con `PLATAFORMA_VOLUMEN_HISTORIAL=1`; datos ficticios; la ficha da tiempos, causa por los planes, la referencia de 500 ms (propuesta, SPEC-CRM-001 §13) y la propuesta sin aplicarla. Sin cambios de producto ni migración.

## IT-173: PASA (por lectura; integrar solo con las condiciones de abajo)

- Reserva: los commits propios tocan solo archivos de la ficha, más `CuentasDeVentas.cs` y `Ventas/LEEME.md` (ampliación del coordinador).
- Mismo resultado (`Ventas.Aplicacion/HistorialDeDocumentos.cs`): total = suma de los dos conteos; orden `creado_en DESC, id DESC` en cada rama, en la unión y en la lectura final; tope = desplazamiento + tamaño en 64 bits; mismos filtros de fecha; vendedor solo en ventas y devoluciones según permiso, como antes.
- Aislamiento: empresa y sucursal en la rama y el conteo de ventas (`filtroVentas`), en la rama y el conteo de devoluciones (`d` y `o`) y en los tres `LEFT JOIN` finales. Valores por parámetro; la sucursal sale de la sesión.
- Migración `ven/0012`: columnas y forma correctas (como `ven/0011`); huella `b60340e80f2d` comprobada con `sha256sum`; ninguna otra rama `iter/IT-17x` o `IT-18x` local añade migraciones de `ven`.
- Pruebas (`HistorialDeDocumentosPruebas.cs`): comparan contra la unión de IT-115 con literales propios: 3 usuarios, 5 rangos, 4 tamaños, empates, última página y una más, otra empresa, sucursal y cliente; índice comprobado en `information_schema`.
- Mutaciones: ninguna ejecutada por el revisor. Las 6 que reporta el programador cubren las de la ficha; las 3 y 6 mueren por error de lectura, no por cuelgue. Por lectura, la rama de ventas sin `ORDER BY` y la de devoluciones sin `d.sucursal_id` también deberían fallar (no demostrado). Quitar `o.empresa_id` u `o.sucursal_id` es equivalente (invariante de datos).

## No verificado (condiciones antes de integrar)

1. Compilación, historial 3/3 y Arquitectura 349/349: solo los afirma la ficha; falta la CI (Linux y Windows) en verde.
2. La versión final de `VolumenDeHistorialDelClientePruebas` no tiene una corrida completa registrada (`docs/iteraciones/IT-173.md`, «Pendiente» 1); las cifras no se reprodujeron.
3. La rama no incluye `main` (`81bbdd32`: IT-167, IT-168, IT-171). No hay archivos en común; falta actualizar la rama y pasar la CI.

## Menores

- `docs/iteraciones/IT-173.md`, «Archivos reservados»: anotar la ampliación y quitar «confirmar»; actualizar «Pendiente» 1 con la última corrida.
- `docs/iteraciones/IT-173.md`, «Referencia de 500 ms» y «Ruido»: la sección del público midió 1188 a 1874 ms en la última corrida; el «cumple» descansa en una repetición aparte.
- `database/migrations/ven/0001_*.sql`: `ix_ven_documento_empresa_id_cliente_id_creado_en` se parece al nuevo índice; evaluar aparte si sobra.
- `VolumenDeHistorialDelClientePruebas.cs:32`: la corrida queda muy cerca del límite de 570 s.

Limpieza: sin procesos ni contenedores propios.
