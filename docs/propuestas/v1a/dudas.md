# Dudas que bloquean V1-a (BORRADOR)

Cada una con recomendación. Las técnicas las decide el coordinador (DEC-240); las de negocio son de
Ortega, o del coordinador con la recomendación escrita mientras dure DEC-240, salvo valores sin fuente,
que quedan «pendiente de dato».

## De negocio

| Id | Pregunta | Bloquea | Recomendación |
|---|---|---|---|
| D-01 | `permisos.md` no tiene `syn.enlace.administrar`, `syn.revision.resolver`, `syn.version.publicar` ni `syn.estado.consultar` (SPEC-SYN-002 §10). ¿Qué roles semilla los traen? | SYN-01 (declaración) | Solo **Administrador de empresa**, con alcance de empresa, igual que `syn.dispositivo.administrar`. Los roles del portal (dueño, dirección, gerente) se agregan con SPEC-SYN-003 P1 **Resuelta en SC-034** |
| D-02 | Límite de velocidad de la subida de la línea base (§8.6 paso 4): depende del internet del negocio | Nada (parámetro) | «Pendiente de dato»: parámetro sin tope por omisión; se fija al instalar |
| D-03 | Margen de crédito rebasado entre sucursales (DEC-140, N3) | Solo V1A-FIN y el flujo de saldo (SYN-06) | «Pendiente de dato»; no entra en SYN-01 a SYN-04 |

Resueltas, sin bloqueo: N1 (DEC-142 punto 3: no habrá otra sucursal antes del portal); N2, N3 (regla),
N5 (DEC-140).

## Técnicas (para el coordinador)

| Id | Pregunta | Bloquea | Recomendación |
|---|---|---|---|
| T-a | Forma de `Anfitrion.Central` | SYN-01 | Proyecto nuevo y delgado que carga los mismos módulos y migraciones y tiene su propio canal del enlace (token del enlace, gzip, límites, correlación, formato de error de `catalogo-api.md` §1). **No** referencia ni mueve archivos de `Anfitrion.Sucursal` (otros carriles los tocan); si algo se duplica, es poco y se unifica en otra iteración |
| T-b | Límite de intentos de `POST /alta` (§10 «límites», sin cifra propia) | SYN-01 | La misma regla de la activación de PC (DEC-094, DEC-212: 5 en 15 min por origen y por código, 15 de espera, 422 uniforme) **Resuelta en SC-034** |
| T-c | `purgableHasta` mientras no exista el respaldo externo verificado del central | SYN-02 | 0: con central, nada se purga hasta que el central declare un respaldo verificado. Es lo seguro (§8.1) **Resuelta en SC-034** |
| T-d | «Suena la alerta» (PS-55, §9.3): no hay sistema de avisos (V1-c) | SYN-02, 03 | Renglón en bitácora con tipo propio y marca en `syn_estado_sucursal`; el aviso visible llega con V1-c **Resuelta en SC-034** |
| T-e | §7.2 no dice cómo sabe SYN qué documento o registro toca una operación (§8.3 punto 5) ni cómo reporta una referencia faltante o de otra empresa (punto 6) | SYN-01 (congela contratos) | `IAplicadorDeEvento` agrega `Claves(sobre)` y `AplicarAsync` devuelve `Aplicado`, `Falta(ref)`, `OtraEmpresa(ref)` o `Error`. Enmienda técnica (SC nueva, como SC-033) **Resuelta en SC-034** |
| T-g | `IExportadorDeLineaBase { Modulo, ExportarAsync, TotalesAsync }` no tiene el lado del central (cargar la parte) ni el día de la conciliación | SYN-01 | Agregar `CargarAsync(parte)` y `TotalesAsync(desde, hasta)`. Misma SC que T-e **Resuelta en SC-034** |
| T-h | SPEC-SYN-002 T1: la historia de E1 sube por línea base; ADR-009 dice que activar el central no migra datos | SYN-04 | ADR nuevo (siguiente libre, ADR-017; ADR-015 está reservado al modo emergencia) que complemente ADR-009. Lo escribe un agente de documentos y lo acepta el coordinador **Resuelta en SC-034** |
| T-i | Vida del código de enlace (§7.1: «con vencimiento», sin cifra) | SYN-01 | Parámetro técnico con el valor del código de PC (15 min, SPEC-SYN-001); revisable **Resuelta en SC-034** |
| T-j | Quitar `uq_core_organizacion_nombre` «en modo central» contradice «no hay migraciones condicionales» (`arquitectura-modular.md` §6) | V1A-K1 | Quitarla en todas las bases: una sucursal tiene una sola organización **Resuelta en SC-034** |
| T-k | `/syn/estado` responde `central: no-configurado`; con enlace, ¿qué valores? | SYN-02 | `no-configurado`, `enlazado`, `sin-conexion`, `suspendido`, `revocado`; se documenta en `catalogo-api.md` **Resuelta en SC-034** |
