# IT-215 — Revisión (ciclo 1 de 2)

**Veredicto: PASA.** Revisado `ee6d3898` (cambio en `84f6ea56`), solo lectura, sin compilar. Falta la segunda revisión con Opus (DEC-170).

- Reserva: los 8 archivos del diff están en la ficha.
- Criterio (DEC-209, H2): `PUT /cat/margenes-minimos` exige `cat.precio.administrar` en la ruta (declarado con alcance de empresa) y `cat.costo.consultar` en `AdministrarMargenes.FijarAsync`, antes de cualquier lectura o escritura (`MargenYEquivalencias.cs:45`). Pruebas: `MargenPermisosPruebas.cs` (cuatro casos: cada permiso por separado, alcance de sucursal y camino correcto, con 403 sin fila ni bitácora).
- Exigir además el costo es correcto: la ruta ya lo exigía antes y SPEC-CAT-001 §5 y §9 pedían ese permiso para escribir el margen; DEC-209 dice «además».
- `GET` no cambia (`RutasDeConceptos.cs:37`): sigue con solo `cat.costo.consultar`. No se le aplicó el permiso nuevo.
- Pantalla: ofrece cambiar solo con ambos permisos; sin el de precios queda en consulta; sin el de costo no pide nada. Pruebas en `margenes.spec.ts`.
- Aislamiento: sin consultas nuevas; las existentes toman la empresa de la sesión. Sin secretos.
- Pruebas existentes que escriben el margen usan el usuario administrador (el programador reporta que pasan).

**Bloqueantes:** ninguno.

**Menores**
- Coordinador, al integrar: `04-architecture/catalogo-api.md:137` y `:614` siguen con solo `cat.costo.consultar`; anotar también en `permisos.md` y `Catalogo/LEEME.md`.
- `permisos.md` §3.2 marca `cat.precio.administrar` como «L» para Gerente, pero la semilla solo lo da al Administrador de empresa: Gerente ya no cambia el margen. Diferencia anterior a esta iteración.

**No verificado:** compilación, pruebas y las 3 mutaciones (reportadas muertas por el programador); no se corrieron aquí. La CI no ha corrido (sin push ni PR): no fusionar sin verde en Linux y Windows.

Limpieza: sin procesos ni contenedores propios.
