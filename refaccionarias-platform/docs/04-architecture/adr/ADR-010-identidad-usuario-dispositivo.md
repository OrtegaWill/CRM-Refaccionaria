# ADR-010: Doble identidad por petición: usuario y dispositivo, con enrolamiento local

- **Estado**: Aceptado el 2026-11-30 por el dueño del producto, que también actúa como responsable técnico (DEC-059)
- **Fecha**: 2026-11-29
- **Origen**: DEC-007; BR-SYN-001, BR-SYN-002; C-17
- **Nota (2026-11-30):** la credencial del dispositivo (token de terminal) se sustituye por el par de claves de ADR-016 (propuesto, DEC-094). El resto de esta decisión se mantiene.

## Contexto

Las fuentes exigen terminales autorizadas además de usuarios, y enrolamiento por código. También hacían depender el enrolamiento de un portal central que llega después.

## Decisión

Cada petición lleva un token de usuario de corta duración y un token de dispositivo. El código de enrolamiento lo genera y lo valida el servidor de la sucursal. Los permisos se consultan en el servidor en cada petición.

## Alternativas consideradas

| Alternativa | Por qué no |
|---|---|
| Solo usuario | No impide operar desde un equipo ajeno. |
| Enrolamiento solo desde el central | Impide instalar la primera sucursal sin internet. |
| Permisos dentro del token | Un cambio de rol no surtiría efecto hasta que venza el token. |

## Consecuencias

- Una terminal robada se bloquea sin cambiar contraseñas.
- Cada operación guarda quién y desde dónde.
- Una consulta de permisos por petición: costo menor, resuelto con caché de corta vida invalidada al cambiar roles.
