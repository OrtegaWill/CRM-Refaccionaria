# IT-259 — Segunda revisión (DEC-170: inventario, dinero y autorizaciones)

**Veredicto: PASA.** Ciclo 1 de 2. Revisado 241e9fde (commits propios 4623f248, 739467b5 y 241e9fde, sobre IT-256).

- **Reserva:** PASA. Los 9 archivos están dentro de la ficha. `catalogo-api.md` solo cambia en la sección de COM.
- **Fórmula C-02:** PASA. El exceso de `ReglasDeCompra.cs:25-28` es el mayor de (buenas previas + buenas + dañadas − comprado) y (dañadas previas + dañadas − comprado). Coincide con el texto de DEC-213: las dañadas no reducen lo pendiente (duda N2). Las 10 unitarias pasan.
- **Concurrencia:** PASA. Las cantidades acumuladas se leen con la compra bloqueada (`Recepciones.cs:174`). La prueba `C_02_dos_recepciones_de_danadas_a_la_vez_no_acumulan_de_mas` retiene la compra: se crea una sola recepción y la otra recibe 428 por 2.
- **Correcciones y cancelaciones:** PASA. Una corrección solo puede bajar cantidades (`Correcciones.cs:134-138`). Las dañadas acumuladas suman las correcciones, que se guardan en negativo (`Recepciones.cs:369`), así que corregir no deja abrir un exceso.
- **Reutilización de la autorización:** PASA. La huella, y con ella el documento, incluye buenas, exceso, buenas previas, dañadas, dañadas previas y almacén de dañados (`Recepciones.cs:193-196`). La prueba confirma `core.autorizacion.no_valida` cuando se presenta otra cantidad.
- **Aislamiento de `ultimoCosto` (C-04):** PASA. `@suc` sale de la sesión en `Seleccion` (`ProductosProveedor.cs:36`) y en sus 4 usos (86, 94, 231, 239). La prueba con 2417.63 muestra que el costo de otra sucursal no aparece.
- **Pruebas locales:** Release `-warnaserror` compila. Integración con `DanadosYUltimoCosto`, `GerenteAutorizaRecepcion` y `CorreccionesYDevoluciones`: 19/19 en el MySQL compartido.

**Mutaciones**
- M1, quitar el almacén de dañados de la huella: **sobrevive** (7/7).
- M2, quitar `sucursal_id` de las cantidades acumuladas (`Recepciones.cs:369`): sobrevive (49/49), pero es **equivalente**. Una línea pertenece a una sola compra, y esa compra se lee ya filtrada por sucursal.

**Menores (no bloquean)**
- M1: ninguna prueba comprueba que la autorización queda ligada al almacén de dañados, aunque la SPEC (precisión C-02) lo pide. Falta un caso con las mismas cantidades y otro `almacenDanadosId`.
- Pendientes fuera de la reserva que ya anotó el programador: el aviso previo en `compra-detalle.ts` y el título «Recibir más de lo comprado».
- Las tres interpretaciones del reporte (tolerancia, `exceso` con dañadas, dañadas previas de `soloDiferencia`) las confirma el coordinador.

**No verificado:** Testcontainers sin el MySQL compartido, ni la batería completa. Los dos quedan a la CI.

Limpieza: sin procesos ni contenedores propios.
