# Saltos de folios (administración)

- **Pantalla:** `saltos-de-folios.ts` (`SaltosDeFoliosPantalla`). Ruta `administracion/saltos-de-folios` (`app.routes.ts`), con la guardia de `syn.salto_folios.solicitar`; sin bandera.
- **Permiso:** `syn.salto_folios.solicitar` ve la sección, el menú y el riel. `syn.salto_folios.firmar` solo firma en el diálogo de autorización o en Autorizaciones.
- **Contrato (SPEC-SYN-002 §8.9, IT-1324):** `GET /syn/saltos-de-folios` y `POST /syn/saltos-de-folios/{id}/firma` con `{ motivo }` (máximo 300, obligatorio) e `Idempotency-Key`. Servicio en `bibliotecas/nucleo/sincronizacion/saltos-de-folios.servicio.ts`.
- **Firma:** el 428 lo atiende el interceptor (bandera `core002`) y reenvía con `autorizacionId` y la misma clave. Si se deja pendiente o se cancela, la propuesta sigue «Falta la firma» y el motivo se conserva; al volver a pulsar, el servidor usa la autorización ya aprobada.
- **Aviso fijo (AC-17):** con una propuesta `pendiente` o `firmado`. No sale en otra pantalla ni se puede cerrar.
- **409** (`syn.salto_folios.transicion_invalida`): no es éxito; aviso y relectura.
- **Respuesta perdida:** el envío queda congelado (`EnvioCongelado`) y se repite igual; si al actualizar la propuesta ya no está pendiente, se suelta.
- **Trampa:** la prueba del diálogo necesita `banderas: { core002: true }` y el presentador real.
- **Pruebas:** `saltos-de-folios.spec.ts` (AC-15 a AC-17) y `saltos-de-folios.servicio.spec.ts`.
