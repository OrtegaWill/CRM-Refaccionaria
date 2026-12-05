# IT-262 — Segunda revisión (DEC-170: inventario y permisos)

- **Revisor:** revisor, Opus, 2026-12-04. Commit revisado: `962978ae` (rama en `f716aa76`). Solo lectura, sin mutaciones.
- **Veredicto: PASA.**

| Comprobación | Resultado |
|---|---|
| Exclusividad | PASA: el commit toca 4 `Rutas*.cs` de `Inventarios.Api`, `LEEME.md` de Inventarios y `LecturaHistoricaInventariosPruebas.cs`; todo en la reserva. |
| Lista de 15 = borrador «Sí» | PASA: coincide con `docs/borradores/rutas-lectura-modulo-apagado.md:80-99`; las 5 «No» (`/aperturas/plantilla`, `/negativos`, `/productos-almacen`, `/resurtido`, `/sin-movimiento`) sin marca; solo `MapGet` marcados. |
| La marca solo abre GET | PASA: `Anfitrion.Sucursal/Canal/CanalDePeticionesMiddleware.cs:138-139` exige `HttpMethods.IsGet`. |
| GET marcados sin escritura, candado ni efecto | PASA: los casos de uso que sirven las 15 (`Consultas.cs:87,167,190,204,228,285`; `Almacenes.cs:57,72,228`; `Conteos.cs:124,151`; `Ajustes.cs:72,105`; `Traspasos.cs:86,92`) solo hacen `SELECT`/`COUNT`; ningún `INSERT/UPDATE/DELETE`, `FOR UPDATE/SHARE`, transacción, bitácora ni evento. Los `FOR UPDATE` de `Conteos.cs:346` y `Traspasos.cs:249` son de rutas de escritura, no de `ObtenerInternoAsync`. |
| Costo protegido por permiso | PASA: `/valuacion` exige `cat.costo.consultar` en el caso de uso (`Consultas.cs:288`); saldos, kardex y líneas de ajuste ocultan el costo sin él (`Consultas.cs:131,158`; `Ajustes.cs:64`); el DTO de traspaso no expone `costo_envio`. Sin cambios en esa lógica. |
| Aislamiento empresa/sucursal | PASA: todas las consultas filtran `empresa_id = @e AND sucursal_id = @s` de la sesión; la prueba fija `valorTotal` 57.05 solo propio y 404 al detalle ajeno (`LecturaHistoricaInventariosPruebas.cs:186-205`). |
| Permiso sigue exigido con INV apagado | PASA: 403 `core.permiso.denegado` sin permisos en las 15 (`:155-162`); 27 rutas negadas con todos los permisos (`:207`). |
| Pruebas con límite de tiempo | PASA: `Fact(Timeout = 300_000)` y `120_000`. |

**Observación (no bloquea):** no hay caso con INV apagado de usuario con `inv.existencia.consultar` y sin `cat.costo.consultar` en `/valuacion`; la regla no cambió y la cubren sus pruebas previas.

**No corrido aquí:** la integración filtrada (carga 8.17 > 8 y encargo de solo lectura); vale el 39/39 del programador y la CI.

Limpieza: sin procesos ni contenedores propios.
