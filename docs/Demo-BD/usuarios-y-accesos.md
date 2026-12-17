# Usuarios y accesos de la demostración (D1, IT-443; accesos verosímiles IT-718, DEC-270)

Sin contraseñas en el repositorio: las definitivas las genera el preparador al instalar (IT-445) y se muestran una vez. El acceso es la inicial del nombre y el primer apellido, en minúsculas y sin acentos; ningún acceso ni nombre dice «demo» (la base se reconoce por su marca `tipo=demo`). Las personas son inventadas.

| Acceso | Nombre | Rol (copia del semilla) | Alcance | Estado |
|---|---|---|---|---|
| relizondo | Ramiro Elizondo Cantú | Administrador de empresa | empresa | activo |
| lmendez | Laura Méndez Ortiz | Gerente de sucursal | sucursal | activo |
| druiz | Diana Paola Ruiz Herrera | Cajero | sucursal | activo |
| mtorres | Miguel Ángel Torres Vega | Cajero | sucursal | activo |
| jnavarro | José Luis Navarro Campos | Vendedor | sucursal | activo |
| bramirez | Benito Ramírez Olguín | Almacenista | sucursal | activo |
| caguilar | Carmen Aguilar Duarte | Comprador | empresa (el rol lo exige) | activo |
| scastaneda | Sofía Castañeda Lira | Administrativo | sucursal | activo |
| esalinas | Eduardo Salinas Prieto | Asesor de servicio | sucursal | activo (taller, §2 bis) |
| arosales | Armando Rosales Ugalde | Jefe de taller | sucursal | activo (taller, §2 bis) |
| phernandez | Pedro Hernández Cortés | Mecánico | sucursal | activo (técnico, taller) |
| jdominguez | Javier Domínguez Reyes | Mecánico | sucursal | activo (técnico, taller) |
| acisneros | Alejandro Cisneros Mora | Mecánico | sucursal | activo (técnico, taller; IT-718) |
| rocampo | Rubén Ocampo Garza | Mecánico | sucursal | activo (técnico, taller; IT-718) |
| tespinoza | Tomás Espinoza Lara | Vendedor | sucursal | desactivado (401 al entrar) |

Son 15 usuarios, 14 activos. Las claves internas `demo.*` (`demo.admin`, `demo.cajero1`…) solo existen en el código del generador y nunca llegan a la base; la tabla de `Datos/textos.json` (`personal`) las traduce a estos accesos.

PCs: `Caja 1 mostrador`, `Caja 2 mostrador`, `Mostrador de ventas` y `PC GENERADORA` (sus llaves se descartan al terminar; en la máquina de la demo se activa una PC nueva con `codigo-primera-pc --confirmar`).
