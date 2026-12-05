# IT-298 — Revisión (DEC-170, compras e inventario; ciclo 1 de 2)

**Veredicto: PASA.** Revisado el HEAD 08d1e7d5 (7eb6ca6a + merge de main) contra origin/main.

- Reserva: PASA. Los 9 archivos están en `Modulos/Compras`, `Pruebas/Integracion/Compras` o en la ficha; sin migraciones. Sin secretos ni datos reales.
- H1 (contrato que consume IT-299): PASA. Lista y detalle mandan siempre `correcciones` y `devoluciones` como arreglos `[{id, folio}]`, aunque estén vacíos (`Recepciones.cs:76-77`, `:115-147`), con filtro por `empresa_id` y `sucursal_id` y parámetros. Coincide con SPEC-COM-001 §5.1 (línea 94) y con `operacion.ts:110`. Prueba: `CorreccionesYDevolucionesPruebas.cs:180-188`.
- H5 frente a DEC-216 y DEC-217: PASA. El respaldo del único almacén no vendible activo (`Recepciones.cs:147-151`, `UnicoNoVendibleAsync` filtra empresa, sucursal y `activo = 1`) se resuelve antes de la huella de exceso (`:200-202`). Omitir el destino o mandarlo explícito da la misma huella, como pide DEC-217. Con dos no vendibles sigue el 422 `com.almacen.no_definido`. Prueba: `CorreccionesYDevolucionesPruebas.cs:546-559`.
- H7 (desborde): PASA. `Validacion.Importes` (`Validacion.cs:73-91`) compara el importe redondeado de cada línea y la suma contra 999,999,999,999.99, el máximo de las dos únicas columnas `DECIMAL(14,2)` (migración com/0001:51 y :96). Se aplica en POST y en PUT (`Compras.cs:266-269`, ruta común `ValidarLineasAsync`). Prueba con el borde exacto: `ComprasPruebas.cs:299-325`.
- H8: PASA (`Correcciones.cs:143-145`; prueba `CorreccionesYDevolucionesPruebas.cs:203-224`). H9: PASA (`Compras.cs:650-651, 667-669`; prueba `AuditoriaDeComprasPruebas.cs:247-276`).
- Pruebas filtradas en una copia propia (clase CorreccionesYDevoluciones y las dos pruebas nuevas): 15/15 en verde, Release con `-warnaserror`.
- Mutaciones, 2 de 3, muertas con falla limpia en 6 a 8 s y no por cuelgue: M1 sin el respaldo del único no vendible, falla la prueba de H5; M2 sin la revisión del total, falla la prueba de H7.
- Menores, no bloquean: (a) la rama va un commit atrás de main (`cc676f23`, solo documentación de IT-313); (b) ninguna prueba ejercita que un no vendible inactivo quede fuera del respaldo (la consulta sí lo filtra); (c) sin PR ni CI todavía. La batería completa, Windows y el formato quedan para la CI.
- Carga del servidor de 16 al empezar: solo se corrió lo filtrado, con los candados de compilación y de pruebas.
- Limpieza: sin procesos ni contenedores propios. Ajenos vistos y no tocados: `demo-posc-pw` y `recorrido-it049-633712`.
