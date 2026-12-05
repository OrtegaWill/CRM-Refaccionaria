# IT-248 — Revisión acotada

**Veredicto: PASA** (revisión estática, sin compilar por encargo). Ciclo 1 de 2. HEAD revisado: `fe6a337b`; commits propios de IT-248: `89283a91` a `96755a02`, más la unión con main (sin conflictos resueltos a mano).

- **Reserva:** cumple. Ficha con ampliación; SPEC-CORE-002 es la enmienda del coordinador.
- **Contrato y permisos:** `margenMinimo` reservado en toda la bitácora y `porcentaje` solo para `cat_margen_minimo`, ambos bajo `cat.costo.consultar`, en valores anteriores y nuevos (`Bitacora.cs:130-131,140-143`; `CatalogoModulo.cs:22-24`). Las reglas de descuento de VEN no se ocultan. Sin SQL nuevo; la empresa sale de la sesión.
- **Pruebas:** `BitacoraCostosPruebas`, dos nuevas con literales propios y `Timeout`: margen nuevo (alta y cambio, con y sin permiso) y registros anteriores. SPEC-CAT-001 §9 y SPEC-CORE-002 §9 coinciden con el código.
- **Mutaciones (análisis estático, no ejecutadas por el revisor):** quitar `margenMinimo` de la lista, muere (`DoesNotContain` de 37.4183); declararlo bajo un permiso que nadie tiene, muere (`GetDecimal` sobre `"[oculto]"`); ignorar `Entidad` en `Ocultos`, muere (la fila `ven_regla_descuento`).
- **Bloqueantes:** ninguno.
- **Menores:** (1) `BitacoraCostosPruebas.cs:97`: el registro anterior solo se simula en el alta (`valores_nuevos`); ocultar por entidad solo en `valoresNuevos` (`Bitacora.cs:130`) sobreviviría. (2) `Modulos/Core/LEEME.md:30` sigue describiendo `CamposReservadosDeBitacora(permiso, campos)` sin la entidad opcional (archivo fuera de la reserva). La ficha aún dice que falta la enmienda de SPEC-CORE-002 y no anota mutaciones de la ampliación. (3) SPEC-CORE-002 también la toca `iter/IT-247-inv-dec212` (§6.4, otro bloque): actualizar con main al integrar la segunda.
- **No verificado:** compilación, ejecución de pruebas, Arquitectura, formato y CI (la rama no está en `origin`; lo corrido consta solo en el reporte del programador: 7/7 y 349/349). Falta CI en verde antes de fusionar.
- Limpieza: sin procesos ni contenedores propios.
