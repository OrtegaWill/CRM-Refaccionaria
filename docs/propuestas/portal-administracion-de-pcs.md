# Portal: administración de computadoras (PC) por sucursal

Origen: lista de capacidades deseadas por Ortega (2026-12-15). Estado: propuesta; nada de lo «Falta» se programa sin especificación aprobada (regla 1). Contraste con SPEC-SYN-001 y SPEC-SYN-003.

| Capacidad | Hoy | Para completarla |
|---|---|---|
| Revocar una PC robada | Ruta en `main` (`POST /pcs/{id}/revocar`, IT-656; segundo factor reciente). Pantalla en curso: IT-678. | Nada más; opcional que el aviso de «pendiente hasta que la sucursal se conecte» sea claro. Con la sucursal caída, el central aún no mira las órdenes pendientes al validar la sesión (pendientes, IT-656). |
| Suspender temporalmente | Ruta en `main` y pantalla en IT-678. Reactivar: solo con el comando local del servidor de la sucursal (SPEC-SYN-003 §8, DEC-101). | Decidir si el portal también reactiva (orden `reactivarPc`): cambia SPEC-SYN-003 y SPEC-SYN-001. |
| Consultar PCs autorizadas por sucursal | `GET /sucursales/{id}/pcs` en `main`; pantalla en IT-678. | Nada. |
| Autorizar una PC nueva | Se activa en la sucursal: código de un solo uso (`GenerarCodigo`, `ActivarDispositivo`, SPEC-SYN-001). Ninguna ruta del portal. | Decidir si el portal genera el código de activación para una sucursal (el portal hoy no opera una sucursal, SPEC-SYN-003 §2). Requiere spec, orden hacia la sucursal y segundo factor. |
| Reasignar una PC a otra caja | No está en ninguna especificación. | Spec nueva: vínculo PC↔caja (¿dónde vive? CORE/POS), quién lo cambia y bitácora. Es dato de la sucursal; el portal solo podría emitir una orden. |
| Historial de accesos | No hay ruta del portal. Las sesiones y los intentos quedan en bitácora de CORE. | Spec nueva: ruta de consulta por PC o sucursal (fecha, usuario, resultado, motivo de rechazo), con paginación y alcance por empresa. |

Siguiente paso sugerido (decisión de Ortega): aprobar cuáles de las tres últimas entran y quién las ejecuta; con eso se escribe la especificación y las fichas (servidor primero, pantalla después).
