# IT-252: segunda revisión (DEC-170, permisos y contrato)

- **Veredicto: PASA.** Ciclo 1 de 2. Revisor con Opus, solo lectura, sobre `509a45cf` (los 4 commits propios hasta `f05d4b1c` y la nota del LEEME).
- **Dónde se corrió:** en una copia propia (`/tmp/claude-0/rev2-IT252`), ya borrada. Compilación Release con `-warnaserror` en verde. Pruebas filtradas `LecturaHistorica|CanalDePeticionesPruebas` contra el MySQL compartido: 56/56, 304 s.

## Comprobaciones

1. **Canal, paso 5** (`Anfitrion.Sucursal/Canal/CanalDePeticionesMiddleware.cs:114-119,138-139`). Con el módulo apagado, solo pasa una petición cuyo método real es `GET` (`HttpMethods.IsGet(Request.Method)`) y cuya ruta lleva la marca. HEAD, OPTIONS, POST, PUT, PATCH y DELETE siguen en 403 `core.modulo.deshabilitado`. La marca solo cambia este paso. Los pasos de dispositivo, sesión, contraseña, tipo de PC (BR-SYN-003) y permiso no se tocaron. En el canal no hay comprobación de licencia que se pudiera relajar: el módulo apagado es la única puerta, y para lo no marcado sigue igual.
2. **Arranque** (`Anfitrion.Sucursal/Arranque/VerificadorArranque.cs:122-138`). Rechaza la marca en una ruta que admita más de un método (GET y POST), en una ruta sin métodos declarados (`Map` sin método da una lista vacía, que también se rechaza) y en CORE y SYN.
3. **Las 9 rutas de VEN** coinciden con las «Sí» de `docs/borradores/rutas-lectura-modulo-apagado.md`. `/reglas-descuento` queda sin marca. En el código hay 9 usos de `.LecturaHistorica()`. Los manejadores y sus servicios solo leen, sin `INSERT`, `UPDATE`, bitácora ni eventos: `Anticipos.ObtenerAsync` y `ListarAsync` (`CargarAsync` con `bloquear:false`, sin `FOR UPDATE`), `ConsultarCotizaciones`, `ImprimirCotizacion` (arma el PDF en memoria), `ConsultarDocumentos` y `ConsultarDevoluciones`. Todos filtran por `empresa_id` y `sucursal_id` de la sesión. Las rutas `ConSesion` siguen pidiendo el permiso dentro del manejador.
4. **Ningún permiso se relaja.** Las 9 rutas conservan su `ConPermiso` o `ConSesion`. La enmienda de `permisos.md` §1 y la de SPEC-CORE-002 D-12 dicen lo mismo que el código.
5. **Pruebas.** `ExigirRutasNegadasAsync` solo deja fuera el GET de las rutas marcadas, y la prueba de VEN exige que las otras 16 sigan en 403. La lista de VEN se compara con el literal aprobado.

## Mutaciones (3, todas mueren)

- **M1.** El arranque acepta GET y POST juntos (`metodos.Count != 1` cambiado por `== 0`). Muere en `DEC_212_H5_..._GET_y_otro_metodo`.
- **M2.** El arranque acepta la marca en CORE y SYN. Mueren los 2 casos de `DEC_212_el_arranque_falla_con_la_marca_en_CORE_o_SYN`.
- **M3.** El canal deja de comprobar el método (`IsGet` quitado). Mueren 5 de 5: POST, PUT, PATCH, DELETE y HEAD.

## Menores (no bloquean)

- No hay prueba explícita de OPTIONS ni de una ruta marcada sin métodos en el arranque. El código ya cubre los dos casos.
- La nota `Modulos/Ventas/LEEME.md` (`509a45cf`) está fuera de la reserva según la propia ficha. Ya lo señaló la primera revisión. Que el coordinador confirme la ampliación.

Limpieza: sin procesos ni contenedores propios.
