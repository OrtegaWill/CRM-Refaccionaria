# CORE — resumen (roles de origen, IT-053)

- **Roles semilla:** `core/0003` crea «Administrador de empresa»; `core/0012` crea ocho más (Gerente de sucursal, Supervisor, Vendedor, Cajero, Almacenista, Comprador, Administrativo, Dirección (consulta)). Sin empresa, identificador fijo, solo el rol.
- **Qué concede cada uno:** lo declara cada módulo en `PermisoDeclarado.RolesSemilla` (`Declaracion*.cs`); `RegistroDePermisos` lo registra al arrancar, solo sobre roles `es_semilla = 1` y sin repetir. Un rol de empresa con el mismo nombre no se toca.
- **Límite de origen:** la entrada `"Rol=0"` concede con límite 0 (matriz «L» sin cifra); sin `=` el permiso va sin tope. Solo valido en permisos con `AdmiteLimite`.
- **Un rol semilla no se edita ni se asigna:** se copia a la empresa (`POST /core/roles/{id}/copiar`) y se asigna la copia (DEC-080).
- **Prueba de la matriz:** `Pruebas/Arquitectura/RolesDeOrigenPruebas.cs` lee `permisos.md`.
- **Trampas:** hay varios roles semilla; toda consulta `WHERE es_semilla = 1` debe filtrar por nombre.
