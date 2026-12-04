# IT-202 — Revisión acotada (ciclo 1 de 2), sobre e2901866

**Veredicto: PASA** (por lectura; sin compilar ni ejecutar, por encargo). Rutas relativas a `refaccionarias-platform/src/backend/`.

- **Reserva (L53):** 18 archivos, todos en la reserva, LEEME incluidos. `CoreModulo.cs` intacto; sin cruce con IT-200 en los archivos revisados; sin commits de `main` pendientes; solo `core/0015`.
- **D-20 opción 1:** PASA. `Modulos/Core/Core.Aplicacion/Transversales/Parametros.cs:131` y `:212`: solo asignaciones de organización, cubre poner, cambiar y quitar; sin rol ni comando nuevos. CP-CORE-60 (3 pruebas). Único escritor de `core_parametro_valor`.
- **R1 y enmienda:** PASA, fiel al plan §2 y §3 (§4, §5.1, §7). `Autorizaciones.cs` aplica excluidos al aprobar (también con credenciales en línea), filtra la lista, rechazar sin cambio, no salen en DTO; consulta nueva con empresa y sucursal. Ajustes y Conteos declaran lo previsto; respaldo de INV se conserva.
- **core/0015:** columna JSON nula tal como dice el plan; huella en `CuentasDeCore.cs:25` (valor no recalculado).
- **AP-1:** PASA. `Modulos/Inventarios/Inventarios.Aplicacion/Apertura.cs:292` repite tras `BloquearAsync`; transacción en lectura confirmada, así que ve lo ya confirmado. Prueba concurrente con límite de tiempo.
- **AP-2:** PASA. `Apertura.cs:175`; prueba por integración (la auditoría pedía unitaria, fuera de reserva).
- **Pruebas:** cubren los casos 1 a 7 del plan §5, con literales propios.
- **Mutaciones:** no ejecutadas aquí. Por lectura, tienen prueba que las mata: quitar excluidos en `ResolverAsync`, quitar la recomprobación de apertura y abrir el nivel organización.
- **Bloqueantes:** ninguno.
- **Menores:** (1) la lista oculta al excluido que no podría aprobar también las solicitudes ya resueltas (`Autorizaciones.cs`, filtro de `ConsultarAutorizaciones`; coherente con el plan). (2) El reporte de la ficha da CP-CORE-60 por pendiente de registrar; ya está en `docs/09-testing/casos-prueba.md:103`.
- **No verificado:** compilación, formato, pruebas y 11 mutaciones (solo reporte del programador); CI inexistente (sin push). No se fusiona sin CI Linux y Windows en verde ni sin la segunda revisión con Opus (DEC-170).
- **Limpieza:** sin procesos ni contenedores propios.
