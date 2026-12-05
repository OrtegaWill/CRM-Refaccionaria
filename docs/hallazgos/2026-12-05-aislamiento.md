# Hallazgos 2026-12-05: aislamiento, permisos, bitácora y autorizaciones (CORE, TER, CAT, CRM)

Auditoría por lectura de `main` (f6ca9d86), sin compilar ni ejecutar. Fuera de alcance: archivos de una
entidad de empresa (IT-292). No repite lo anotado en `docs/iteraciones/` (en particular IT-200-revision-2,
`monedaId` de condiciones de TER) ni en `docs/huecos-pos-2026-12-03.md`.

## H-1. «Moneda en uso» se calcula con las empresas de toda la base (baja)

- **Dónde:** `refaccionarias-platform/src/backend/Modulos/Core/Core.Aplicacion/Transversales/Catalogos.cs:308`
  (llamado desde `:190` al desactivar o cambiar la clave de un elemento).
- **Regla:** BR-CORE-001 (regla dura 4); SPEC-CORE-002 §5 `PUT /core/catalogos/{nombre}/{id}`, 422
  `core.catalogo.en_uso` «al desactivar algo que se usa».
- **Defecto:** la comprobación cuenta `core_empresa` por `moneda = clave` sin filtrar empresa ni organización.
  Solo se editan monedas propias de la empresa de la sesión (`:160`), pero la clave puede repetirse en la moneda
  propia de otra empresa.
- **Escenario:** las empresas A y B tienen cada una su moneda propia con la misma clave y B la usa como moneda de la
  empresa. A no puede desactivar ni renombrar la suya (422 `core.catalogo.en_uso`) aunque nadie de A la use, y la
  respuesta revela que otra empresa del servidor usa esa clave.
- **Corrección mínima:** en `Catalogos.cs:308`, contar solo la empresa dueña del elemento
  (`WHERE id = @e AND moneda = @m` con la empresa de la sesión; para una moneda general, `empresa_id IS NULL`,
  mantener la cuenta global). Prueba de integración en `Pruebas/Integracion/Core/` (archivo de catálogos): dos
  empresas con la misma clave propia; A desactiva la suya → 200.

## Revisado sin defecto demostrable

- **CRM** (`Crm.Api/RutasDeCrm.cs`, `Crm.Aplicacion/*`): escrituras con `crm.actividad.registrar` e idempotencia;
  lecturas con `.ConSesion()` exigen uno de los dos permisos en el caso de uso; tareas por empresa y sucursal con
  visibilidad propia o `consultar_todas` (`Tareas.cs:78`); interacciones por empresa (SPEC-CRM-001 §6.1 punto 8);
  sección de la vista única por empresa y sucursal de la sesión (`HistorialDeSeguimiento.cs:30-40`).
- **CORE usuarios y roles:** alcance propio y control de escalada al asignar (`CasosDeUsoDeUsuario.cs:309-347`) y
  al crear, editar o copiar roles (`CasosDeUsoDeRol.cs:124,218,280`); DEC-102 en cambios de estado; los permisos de
  administración exigen alcance de empresa y el evaluador los ignora en alcance de sucursal
  (`EvaluadorDePermisos.cs:47`).
- **CORE autorizaciones:** uso único, exacto y del solicitante (`Autorizaciones.cs:185-204,252-264`); resolver
  exige el permiso de la acción, respeta exclusiones, autoautorización por parámetro y límite (`:482-519`); todo por
  empresa y sucursal de la sesión.
- **CORE parámetros, módulos, bitácora y series:** nivel tomado de la sesión (`Parametros.cs:157-158`), nivel
  organización solo con asignación de organización (`:212-220`); bitácora por empresa con campos reservados.
- **TER:** permisos por ruta conforme a SPEC-TER-001 §5; consultas y fotos de evento con `empresa_id`; vista
  única omite secciones sin permiso (`Unidades.cs:687-693`).
- **CAT:** costo solo con `cat.costo.consultar` en conceptos, historial, importación y bitácora
  (`Conceptos.cs:139,816-835`; `CatalogoModulo.cs:22-24`); precio bajo costo con autorización BR-CORE-004
  (`ListasYPrecios.cs:361-381,626-647`).

Limpieza: sin procesos ni contenedores propios (solo lectura).
