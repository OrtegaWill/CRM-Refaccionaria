# IT-162 — Revisión acotada, ciclo 1 (solo lectura, sin compilar ni correr pruebas)
**PASA** (lectura del diff `ac0f9c1a`..`2160c603`). H3 cerrado: `credito/saldos-favor.ts:102-110` + `inventarios/lista-inv-resumen.ts:20-28` (solo la última petición escribe; sin cliente o con error no hay total).
H4 cerrado: `inventarios/valuacion.ts:132-141` (importe y moneda atados a fecha y almacén). H5 cerrado: `inventarios/reservas.ts:215` e `inventarios/ubicaciones.ts:213-215` releen tras error y conservan el aviso.
H2: ningún caso declara «no registrado» algo enviado (`nucleo/comun/envio-congelado.ts`: red, 5xx, 408, 429, en_proceso y 401/403 del reintento siguen por confirmar) ni bloquea sin salida (cierre con aviso, `ajuste-formulario-envio.ts:22-27`).
Límite conocido de H2: al salir la sesión (`ajuste-formulario.ts:217-221`, `traspaso-formulario.ts:174-178`), recargar o cerrar con aviso se descarta la clave y puede duplicarse; falta consulta en el servidor.
No verificado aquí: ejecución de pruebas (queda a la CI) ni mutaciones; pendiente releer la lista al cerrar el panel sin confirmar.
