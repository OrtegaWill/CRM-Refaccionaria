#!/usr/bin/env python3
"""Genera las plantillas .xlsx de la configuración inicial de la sucursal.

Uso (desde la raíz del repositorio):
    python3 docs/guias/plantillas-importacion/generar-plantillas.py

Requiere openpyxl (pip install openpyxl en un entorno virtual; nunca global).

Qué hace:
  1. Lee del código del servidor los encabezados EXACTOS que aceptan los importadores
     (CAT, TER, INV, FIN y el paquete de AUT) y los compara con los que este guion
     espera. Si el código cambió, se detiene: hay que revisar la plantilla y la guía.
  2. Escribe una plantilla por dato (hojas «Instrucciones», «Datos» u hojas por sección,
     y «Listas»), con una fila de EJEMPLO inventada, en gris y cursiva.
  3. Vuelve a abrir cada archivo y comprueba que abre y que sus encabezados son los del
     importador (o los declarados, en las plantillas «para captura»).

Ningún dato es real: claves, nombres e importes de ejemplo son inventados y llevan la
palabra EJEMPLO. No hay RFC, teléfonos, correos, dominios ni IP reales.
"""
from __future__ import annotations

import re
import sys
from pathlib import Path

from openpyxl import Workbook, load_workbook
from openpyxl.comments import Comment
from openpyxl.styles import Alignment, Font, PatternFill
from openpyxl.utils import get_column_letter
from openpyxl.worksheet.datavalidation import DataValidation

AQUI = Path(__file__).resolve().parent
RAIZ = AQUI.parents[2]
BACK = RAIZ / "refaccionarias-platform" / "src" / "backend" / "Modulos"

FILAS_CON_VALIDACION = 5001  # encabezado + 5 000 filas

GRIS = Font(italic=True, color="808080")
NEGRITA = Font(bold=True)
OBLIGATORIA = PatternFill("solid", fgColor="F8CBAD")
OPCIONAL = PatternFill("solid", fgColor="DDEBF7")
TITULO = Font(bold=True, size=14)
AVISO = Font(bold=True, color="C00000")


# ---------------------------------------------------------------- lectura del código
def columnas_del_codigo(relativo: str, nombre: str = "Columnas") -> list[str]:
    """Las columnas de `public static IReadOnlyList<string> Columnas { get; } = [ ... ];`."""
    texto = (BACK / relativo).read_text(encoding="utf-8")
    m = re.search(nombre + r"\s*\{\s*get;\s*\}\s*=\s*\[(.*?)\];", texto, re.S)
    if not m:
        sys.exit(f"No encontré «{nombre}» en {relativo}")
    return re.findall(r'"([^"]+)"', m.group(1))


def secciones_de_aut() -> dict[str, tuple[list[str], list[str]]]:
    """Secciones del paquete de AUT: [Seccion] = (["oblig", ...], ["opc", ...])."""
    texto = (BACK / "Automotriz/Automotriz.Aplicacion/PaqueteDeCatalogo.cs").read_text(encoding="utf-8")
    constantes = dict(re.findall(r'public const string (\w+) = "(\w+)";', texto))
    resultado = {}
    for clave, obl, opc in re.findall(r"\[(\w+)\] = \(\[(.*?)\], \[(.*?)\]\)", texto):
        resultado[constantes[clave]] = (re.findall(r'"([^"]+)"', obl), re.findall(r'"([^"]+)"', opc))
    return resultado


ESPERADO = {
    "cat": ["codigo", "nombre", "tipo", "unidad", "categoria", "marca", "descripcion", "costo_referencia", "codigo_barras", "lista", "precio", "impuesto"],
    "ter": ["clave_externa", "nombre", "tipo_persona", "nombre_comercial", "identificador_fiscal", "roles", "clasificacion",
            "contacto_nombre", "contacto_puesto", "telefono", "telefono_alterno", "correo",
            "direccion_tipo", "calle", "numero_exterior", "numero_interior", "colonia", "municipio", "estado", "codigo_postal", "pais", "referencias",
            "lista_precio", "descuento_porcentaje", "descuento_tope", "descuento_desde", "descuento_hasta",
            "condiciones_pago", "plazo_entrega_dias", "moneda"],
    "inv": ["codigo", "cantidad", "costo_unitario"],
    "fin": ["cliente", "tipo", "referencia", "fecha_documento", "vence", "saldo", "observaciones"],
}

CODIGO = {
    "cat": columnas_del_codigo("Catalogo/Catalogo.Aplicacion/Importaciones.cs"),
    "ter": columnas_del_codigo("Terceros/Terceros.Aplicacion/LectorDePlantillaDeTerceros.cs"),
    "inv": columnas_del_codigo("Inventarios/Inventarios.Aplicacion/Apertura.cs"),
    "fin": columnas_del_codigo("Finanzas/Finanzas.Aplicacion/SaldosIniciales.cs"),
}
for k, v in CODIGO.items():
    if v != ESPERADO[k]:
        sys.exit(f"El importador {k} cambió en el código: {v}. Revise la plantilla y la guía antes de regenerar.")

AUT = secciones_de_aut()
AUT_ESPERADO = {
    "marcas": (["clave", "nombre"], []),
    "modelos": (["marca", "clave", "nombre"], []),
    "configuraciones": (["marca", "modelo", "anio"], ["motor", "region"]),
    "tiposParte": (["clave", "nombre", "nivel"], ["padre", "dependeDeMotor"]),
    "partes": (["numero", "tipoParte"], ["marcaParte", "descripcion"]),
    "aplicaciones": (["numeroParte", "marca", "modelo", "anio", "posicion", "lado", "fuente"], ["marcaParte", "motor", "region", "nota"]),
    "referenciasCruzadas": (["numeroOrigen", "numeroDestino", "tipo", "fuente"], ["nota"]),
    "sinonimos": (["termino"], ["tipoParte", "numeroParte", "marcaParte"]),
    "vinculos": (["codigoConcepto", "numeroParte", "tipoOpcion"], ["marcaParte"]),
    "numerosAlternos": (["codigoConcepto", "numero"], []),
}
if AUT != AUT_ESPERADO:
    sys.exit(f"Las secciones del paquete de AUT cambiaron en el código: {AUT}. Revise antes de regenerar.")

# Listas cerradas que el servidor valida (archivo:línea en la guía).
ROLES_SEMILLA = ["Administrador de empresa", "Gerente de sucursal", "Supervisor", "Vendedor", "Cajero", "Almacenista", "Comprador",
                 "Administrativo", "Dirección (consulta)", "Asesor de servicio", "Jefe de taller", "Mecánico"]
TIPOS_PC = ["caja", "mostrador", "almacen", "administracion", "taller"]
TIPOS_MOTIVO = ["inventario", "cancelacionVenta", "devolucionVenta", "devolucionAnticipo", "movimientoCaja", "perdidaCotizacion",
                "reversaAbono", "reversaSaldoInicial", "cancelacionRequisicion", "rechazoRequisicion", "cancelacionOrden", "cierreOrden",
                "correccionRecepcion", "devolucionProveedor", "cancelacionDocumentoProveedor", "formaPagoProveedor",
                "reversaPagoProveedor", "perdidaOportunidad (CRM)"]


# ---------------------------------------------------------------- definición de las plantillas
def col(nombre, obligatoria, descripcion, lista=None, texto=False):
    return {"nombre": nombre, "obligatoria": obligatoria, "descripcion": descripcion, "lista": lista, "texto": texto}


PIE_CSV = [
    "",
    "CÓMO SE SUBE (el sistema NO lee .xlsx; lo rechaza con el mensaje «Excel directo no se lee»):",
    "  1. Borre la fila de EJEMPLO (la gris, en cursiva).",
    "  2. Archivo > Guardar como > «CSV UTF-8 (delimitado por comas)» (.csv), solo la hoja «Datos».",
    "     También se acepta «CSV (delimitado por comas)» (Windows-1252) y separador punto y coma.",
    "  3. En la pantalla de importación, primero SIMULAR; revisar el reporte por fila; luego APLICAR el mismo archivo.",
    "     Con un solo error no se aplica nada (todo o nada).",
    "  Números: punto decimal y sin separador de miles (12.50, nunca 12,50 ni 1,250.00).",
    "  Fechas: texto AAAA-MM-DD (la columna ya está en formato texto para que Excel no la cambie).",
    "  Encabezado: no lo cambie, no lo traduzca y no agregue columnas: una columna desconocida rechaza el archivo.",
]

PIE_CAPTURA = [
    "",
    "ESTA PLANTILLA NO SE IMPORTA: el sistema aún no tiene importador para este dato.",
    "Sirve para que el cliente entregue la información ordenada y para capturarla a mano en la pantalla indicada.",
    "Los encabezados son los campos que pide la pantalla o la API del sistema (ver la guía), no un formato de archivo.",
]

PLANTILLAS = [
    # 01 ---------------------------------------------------------------------------------
    {
        "archivo": "01-unidades-categorias-marcas.xlsx",
        "titulo": "Unidades de medida, categorías y marcas (CAT)",
        "importable": False,
        "instrucciones": [
            "Para qué: los productos citan unidad, categoría y marca por su CLAVE. Deben existir antes de importar el catálogo.",
            "Orden: paso 7 de la guía. Va antes de impuestos/listas y del catálogo de productos.",
            "Pantalla: Catálogo > Clasificaciones (alta una por una).",
            "Reglas: clave hasta 50 caracteres, nombre hasta 200; la clave se escribe en el catálogo EXACTAMENTE igual (distingue mayúsculas).",
            "Nunca se borran: se desactivan. Una unidad puede llevar conversiones a otra (factor), se capturan en la pantalla.",
            "La categoría admite una categoría padre (por su clave) para formar árbol.",
            "No llenar: identificadores internos.",
        ] + PIE_CAPTURA,
        "hojas": [{
            "nombre": "Datos",
            "columnas": [
                col("catalogo", True, "unidad, categoria o marca", "catalogos"),
                col("clave", True, "Clave corta; es la que se escribe en la plantilla del catálogo", texto=True),
                col("nombre", True, "Nombre visible"),
                col("categoria_padre", False, "Solo categorías: clave de la categoría padre", texto=True),
            ],
            "ejemplos": [["unidad", "EJEMPLO-PZA", "EJEMPLO Pieza", ""], ["categoria", "EJEMPLO-FRENOS", "EJEMPLO Frenos", ""],
                         ["marca", "EJEMPLO-MARCA", "EJEMPLO Marca", ""]],
        }],
        "listas": {"catalogos": ["unidad", "categoria", "marca"]},
    },
    # 02 ---------------------------------------------------------------------------------
    {
        "archivo": "02-impuestos-y-listas-de-precio.xlsx",
        "titulo": "Impuestos y listas de precios (CAT)",
        "importable": False,
        "instrucciones": [
            "Para qué: los precios del catálogo se importan a una lista por su CLAVE; el impuesto se asigna a cada concepto.",
            "Orden: paso 8 de la guía. Después de monedas (ya vienen MXN y USD) y antes del catálogo.",
            "Pantallas: Catálogo > Impuestos; Catálogo > Listas de precios.",
            "Reglas impuesto: clave, nombre y tasa (decimal). La tasa la da el contador del cliente: NO la invente.",
            "Reglas lista: clave (hasta 50), nombre, moneda, si el precio INCLUYE impuesto, activa.",
            "Después: en Administración > Parámetros fijar «ven.lista_precio_por_omision» con la lista de mostrador.",
            "El impuesto se asigna a cada concepto con la columna «impuesto» de la plantilla 08 (claves de esta hoja separadas por «|») o con el impuesto por omisión de la empresa (parámetro «cat.importacion.impuestos_por_omision»).",
        ] + PIE_CAPTURA,
        "hojas": [
            {"nombre": "Impuestos", "columnas": [
                col("clave", True, "Clave del impuesto", texto=True),
                col("nombre", True, "Nombre visible"),
                col("tasa", True, "Tasa decimal que indica el contador (no inventar)"),
            ], "ejemplos": [["EJEMPLO-IMP", "EJEMPLO impuesto (tasa la da el contador)", ""]]},
            {"nombre": "ListasDePrecio", "columnas": [
                col("clave", True, "Clave de la lista: es la que va en la columna «lista» del catálogo", texto=True),
                col("nombre", True, "Nombre visible"),
                col("descripcion", False, "Texto libre"),
                col("moneda", True, "Clave de moneda", "monedas"),
                col("impuesto_incluido", True, "si / no", "si_no"),
            ], "ejemplos": [["EJEMPLO-MOSTRADOR", "EJEMPLO Mostrador", "", "MXN", "si"]]},
        ],
        "listas": {"monedas": ["MXN", "USD"], "si_no": ["si", "no"]},
    },
    # 03 ---------------------------------------------------------------------------------
    {
        "archivo": "03-almacenes-y-ubicaciones.xlsx",
        "titulo": "Almacenes y ubicaciones (INV)",
        "importable": False,
        "instrucciones": [
            "Para qué: la existencia inicial, la venta, las compras y las devoluciones salen de o entran a un almacén.",
            "Orden: paso 6 de la guía. La instalación NO crea ningún almacén.",
            "Pantalla: Existencias > Almacenes.",
            "Reglas: tipo «vendible» (mostrador) o «noVendible» (dañado/devuelto). Clave y nombre obligatorios.",
            "Ubicaciones (opcional): anaquel/pasillo dentro de un almacén, con nivel y padre.",
            "Después: Parámetros «ven.almacen_venta», «ven.almacen_no_vendible», «com.almacen_danados» y (taller) «tal.almacen_surtido».",
        ] + PIE_CAPTURA,
        "hojas": [
            {"nombre": "Almacenes", "columnas": [
                col("clave", True, "Clave corta", texto=True), col("nombre", True, "Nombre visible"),
                col("tipo", True, "vendible o noVendible", "tipos_almacen"),
            ], "ejemplos": [["EJEMPLO-PRINCIPAL", "EJEMPLO Almacén principal", "vendible"], ["EJEMPLO-DANADOS", "EJEMPLO Dañados", "noVendible"]]},
            {"nombre": "Ubicaciones", "columnas": [
                col("almacen", True, "Clave del almacén", texto=True), col("nivel", True, "zona, pasillo, anaquel, nivel o posicion", "niveles_ubicacion"),
                col("clave", True, "Clave de la ubicación", texto=True), col("nombre", True, "Nombre visible"),
                col("padre", False, "Clave de la ubicación padre", texto=True),
            ], "ejemplos": [["EJEMPLO-PRINCIPAL", "pasillo", "EJEMPLO-P1", "EJEMPLO Pasillo 1", ""]]},
        ],
        "listas": {"tipos_almacen": ["vendible", "noVendible"], "niveles_ubicacion": ["zona", "pasillo", "anaquel", "nivel", "posicion"]},
    },
    # 04 ---------------------------------------------------------------------------------
    {
        "archivo": "04-usuarios-y-roles.xlsx",
        "titulo": "Usuarios y roles (CORE)",
        "importable": False,
        "instrucciones": [
            "Para qué: cada persona entra con su usuario; lo que puede hacer lo dan sus roles y su alcance.",
            "Orden: paso 2 de la guía (después de cambiar la contraseña del administrador).",
            "Pantallas: Administración > Roles (copiar un rol semilla y ajustar) y Administración > Usuarios.",
            "Reglas: los roles semilla no se asignan directo: se copian a la empresa y se asigna la copia.",
            "Alcance: empresa (todas las sucursales) o sucursal.",
            "La contraseña inicial la genera el servidor y se entrega en persona; NO la escriba en esta hoja.",
            "Límites de descuento por rol: los decide el cliente; no los invente.",
        ] + PIE_CAPTURA,
        "hojas": [{"nombre": "Datos", "columnas": [
            col("nombre_acceso", True, "Usuario para entrar", texto=True), col("nombre", True, "Nombre de la persona"),
            col("rol", True, "Rol (copia del semilla)", "roles"), col("alcance", True, "empresa o sucursal", "alcances"),
            col("sucursal", False, "Código de sucursal si el alcance es sucursal", texto=True),
        ], "ejemplos": [["ejemplo.cajero", "EJEMPLO Persona Cajera", "Cajero", "sucursal", "EJEMPLO-S1"]]}],
        "listas": {"roles": ROLES_SEMILLA, "alcances": ["empresa", "sucursal"]},
    },
    # 05 ---------------------------------------------------------------------------------
    {
        "archivo": "05-pcs-y-cajas.xlsx",
        "titulo": "PCs (dispositivos) y cajas (SYN, POS)",
        "importable": False,
        "instrucciones": [
            "Para qué: cada PC se activa con un código de un solo uso; cada caja cobra en una PC.",
            "Orden: paso 3 (PCs) y paso 13 (cajas) de la guía.",
            "Pantallas: Administración > PCs (código de activación); Ventas/Caja > Cajas.",
            "Reglas PC: tipo de terminal = caja, mostrador, almacen, administracion o taller (decide qué módulos abre).",
            "Reglas caja: clave, nombre y la PC donde cobra.",
            "Fondo inicial: se captura al abrir cada turno, no aquí.",
        ] + PIE_CAPTURA,
        "hojas": [
            {"nombre": "PCs", "columnas": [
                col("nombre_pc", True, "Nombre único de la PC"), col("tipo", True, "Tipo de terminal", "tipos_pc"),
                col("ubicacion", False, "Dónde está (texto libre para el instalador)"),
            ], "ejemplos": [["EJEMPLO Caja 1", "caja", "EJEMPLO mostrador norte"]]},
            {"nombre": "Cajas", "columnas": [
                col("clave", True, "Clave de la caja", texto=True), col("nombre", True, "Nombre visible"),
                col("nombre_pc", True, "PC donde cobra (de la hoja PCs)"),
            ], "ejemplos": [["EJEMPLO-C1", "EJEMPLO Caja 1", "EJEMPLO Caja 1"]]},
        ],
        "listas": {"tipos_pc": TIPOS_PC},
    },
    # 06 ---------------------------------------------------------------------------------
    {
        "archivo": "06-motivos-y-formas-de-pago.xlsx",
        "titulo": "Motivos y formas de pago (CORE)",
        "importable": False,
        "instrucciones": [
            "Para qué: ajustes, cancelaciones, devoluciones, movimientos de caja y reversas piden un MOTIVO de catálogo.",
            "La base nueva NO trae motivos: sin ellos esas operaciones no se pueden registrar.",
            "Formas de pago: vienen efectivo, tarjeta y transferencia (marcadas «valor de prueba»): confirmar o ajustar con el cliente.",
            "Orden: paso 5 de la guía.",
            "Pantalla: Administración > Catálogos (monedas, formas de pago, motivos, divisiones territoriales).",
            "Los textos de los motivos los decide el cliente; no los invente.",
        ] + PIE_CAPTURA,
        "hojas": [
            {"nombre": "Motivos", "columnas": [
                col("tipo", True, "Tipo de motivo que declaran los módulos", "tipos_motivo"),
                col("clave", True, "Clave", texto=True), col("descripcion", True, "Texto visible"),
            ], "ejemplos": [["inventario", "EJEMPLO-MERMA", "EJEMPLO texto del cliente"]]},
            {"nombre": "FormasDePago", "columnas": [
                col("clave", True, "Clave", texto=True), col("descripcion", True, "Texto visible"),
                col("confirmada", True, "si / no", "si_no"),
            ], "ejemplos": [["EJEMPLO-VALE", "EJEMPLO forma de pago", "no"]]},
        ],
        "listas": {"tipos_motivo": TIPOS_MOTIVO, "si_no": ["si", "no"]},
    },
    # 07 ---------------------------------------------------------------------------------
    {
        "archivo": "07-terceros-clientes-proveedores.xlsx",
        "titulo": "Clientes y proveedores (TER) — IMPORTABLE",
        "importable": True,
        "codigo": "ter",
        "instrucciones": [
            "Para qué: alta o actualización masiva de clientes y proveedores, con un contacto, una dirección y condiciones.",
            "Orden: paso 10 de la guía. Antes: clasificaciones de terceros, listas de precios (si usa «lista_precio») y monedas.",
            "Pantalla: Clientes > Importación (permiso de importar terceros). Plantilla vacía: botón de descarga de la pantalla.",
            "Obligatorias en el encabezado: clave_externa, nombre, roles. En un tercero NUEVO nombre y roles son obligatorios en la fila.",
            "clave_externa (hasta 50) identifica la ficha: si ya existe se actualiza. Es la clave que usarán los saldos iniciales.",
            "roles: cliente, proveedor o cliente|proveedor. tipo_persona: fisica o moral (vacío = ficha incompleta, aviso).",
            "Contacto: necesita al menos un teléfono o un correo. Dirección: si trae datos, direccion_tipo es obligatorio.",
            "Condiciones de cliente (lista_precio, descuento_*) exigen rol cliente; de proveedor (condiciones_pago, plazo_entrega_dias, moneda) rol proveedor.",
            "descuento_porcentaje 0 a 100; descuento_tope >0 a 100; hasta 4 decimales. Fechas AAAA-MM-DD; plazo_entrega_dias entero >= 0.",
            "Límite: 5 MB y 50 000 filas; más de 5 000 se aplican en segundo plano. El «Público en general» no se puede tocar.",
            "Siempre se simula primero: aplicar exige la huella de una simulación del mismo archivo.",
            "No llenar: identificadores internos, empresa ni sucursal (los pone la sesión).",
        ] + PIE_CSV,
        "hojas": [{"nombre": "Datos", "columnas": [
            col("clave_externa", True, "Clave propia del cliente/proveedor (hasta 50)", texto=True),
            col("nombre", True, "Razón social o nombre (hasta 200)"),
            col("tipo_persona", False, "fisica o moral", "tipos_persona"),
            col("nombre_comercial", False, "Hasta 200"),
            col("identificador_fiscal", False, "Hasta 20; se guarda en mayúsculas", texto=True),
            col("roles", True, "cliente | proveedor | cliente|proveedor", "roles_tercero"),
            col("clasificacion", False, "Clave de una clasificación de terceros activa", texto=True),
            col("contacto_nombre", False, "Hasta 200"), col("contacto_puesto", False, "Hasta 100"),
            col("telefono", False, "Hasta 30", texto=True), col("telefono_alterno", False, "Hasta 30", texto=True),
            col("correo", False, "Hasta 200"),
            col("direccion_tipo", False, "fiscal, entrega o cobranza (obligatorio si hay dirección)", "tipos_direccion"),
            col("calle", False, "Hasta 200"), col("numero_exterior", False, "Hasta 30", texto=True), col("numero_interior", False, "Hasta 30", texto=True),
            col("colonia", False, "Hasta 100"), col("municipio", False, "Hasta 100"), col("estado", False, "Hasta 100"),
            col("codigo_postal", False, "Hasta 10", texto=True), col("pais", False, "Hasta 100"), col("referencias", False, "Hasta 500"),
            col("lista_precio", False, "Clave de lista activa (rol cliente)", texto=True),
            col("descuento_porcentaje", False, "0 a 100 (rol cliente)"), col("descuento_tope", False, ">0 a 100 (rol cliente)"),
            col("descuento_desde", False, "AAAA-MM-DD", texto=True), col("descuento_hasta", False, "AAAA-MM-DD", texto=True),
            col("condiciones_pago", False, "Texto hasta 500 (rol proveedor)"),
            col("plazo_entrega_dias", False, "Entero >= 0 (rol proveedor)"),
            col("moneda", False, "Clave de moneda activa (rol proveedor)", "monedas"),
        ], "ejemplos": [["EJEMPLO-CLI-001", "EJEMPLO Cliente Inventado", "moral", "", "", "cliente", "", "", "", "", "", "",
                         "", "", "", "", "", "", "", "", "", "", "", "", "", "", "", "", "", ""]]}],
        "listas": {"tipos_persona": ["fisica", "moral"], "roles_tercero": ["cliente", "proveedor", "cliente|proveedor"],
                   "tipos_direccion": ["fiscal", "entrega", "cobranza"], "monedas": ["MXN", "USD"]},
    },
    # 08 ---------------------------------------------------------------------------------
    {
        "archivo": "08-catalogo-conceptos-y-precios.xlsx",
        "titulo": "Catálogo de productos y servicios con precio (CAT) — IMPORTABLE",
        "importable": True,
        "codigo": "cat",
        "instrucciones": [
            "Para qué: alta o actualización masiva de conceptos (productos y servicios) y, opcionalmente, un precio en una lista.",
            "Orden: paso 9 de la guía. Antes: unidades, categorías, marcas, listas de precios (plantillas 01 y 02).",
            "Pantalla: Catálogo > Importación (permiso de administrar productos; precio: administrar precios; costo: consultar costo).",
            "Solo «codigo» es obligatoria en el encabezado. En un concepto NUEVO: nombre, tipo (producto|servicio) y unidad.",
            "codigo hasta 50; nombre hasta 200; descripcion hasta 5 000. Si el código ya existe, la fila lo actualiza; el tipo no cambia.",
            "unidad, categoria, marca y lista se escriben con la CLAVE exacta de un registro activo.",
            "costo_referencia: >= 0, hasta 4 decimales. precio: hasta 2 decimales; «lista» y «precio» van juntos.",
            "Un precio por debajo del costo NO se importa (exige autorización): se captura aparte.",
            "codigo_barras: distinto del código y no repetido en otro concepto.",
            "impuesto: claves de impuestos activos (plantilla 02) separadas por «|», escritas exactas y sin tasas; reemplaza los del concepto. «-» deja el concepto SIN impuestos (no es exento). Una clave que contenga «|» no se puede citar.",
            "Celda impuesto vacía: un concepto existente no cambia; uno nuevo recibe los impuestos por omisión de la empresa (parámetro «cat.importacion.impuestos_por_omision», vacío por omisión) y, si no hay, es error si la columna está presente (escriba «-» si no lleva). Sin la columna, el nuevo nace sin impuestos.",
            "La importación no cambia «maneja existencias» (los productos sí manejan existencias por omisión).",
            "Límite: 5 MB y 50 000 filas; más de 5 000 en segundo plano. Con precios, impuestos o más de 5 000 filas, aplicar exige simular antes.",
            "Una fila por concepto: para varias listas de precio, suba otro archivo con la misma clave y la otra lista.",
        ] + PIE_CSV,
        "hojas": [{"nombre": "Datos", "columnas": [
            col("codigo", True, "Código interno (hasta 50)", texto=True), col("nombre", False, "Obligatorio en concepto nuevo (hasta 200)"),
            col("tipo", False, "producto o servicio (obligatorio en nuevo)", "tipos_concepto"),
            col("unidad", False, "Clave de unidad activa (obligatoria en nuevo)", texto=True),
            col("categoria", False, "Clave de categoría activa", texto=True), col("marca", False, "Clave de marca activa", texto=True),
            col("descripcion", False, "Hasta 5 000"), col("costo_referencia", False, "Punto decimal, hasta 4 decimales"),
            col("codigo_barras", False, "Hasta 50", texto=True), col("lista", False, "Clave de lista activa (con precio)", texto=True),
            col("precio", False, "Punto decimal, hasta 2 decimales (con lista)"),
            col("impuesto", False, "Claves de impuestos activos separadas por | ; «-» = sin impuestos (hasta 500)", texto=True),
        ], "ejemplos": [["EJEMPLO-0001", "EJEMPLO Balata inventada", "producto", "EJEMPLO-PZA", "EJEMPLO-FRENOS", "EJEMPLO-MARCA", "", "", "", "", "", "EJEMPLO-IMP"]]}],
        "listas": {"tipos_concepto": ["producto", "servicio"]},
    },
    # 09 ---------------------------------------------------------------------------------
    {
        "archivo": "09-existencia-inicial.xlsx",
        "titulo": "Existencia inicial por almacén (INV) — IMPORTABLE",
        "importable": True,
        "codigo": "inv",
        "instrucciones": [
            "Para qué: cargar las piezas que hay en el almacén el día de arranque (entrada de apertura, con su costo).",
            "Orden: paso 11 de la guía. Antes: almacén creado y catálogo importado. Un archivo por almacén (se elige en la pantalla).",
            "Pantalla: Existencias > Existencia inicial (permiso de registrar movimientos y de consultar costo).",
            "Encabezado EXACTO y en este orden: codigo,cantidad,costo_unitario. Las tres son obligatorias en cada fila.",
            "codigo: código interno, de barras o secundario de un producto que maneje existencias.",
            "cantidad > 0, hasta 4 decimales. costo_unitario >= 0, hasta 4 decimales. Producto no repetido en el archivo.",
            "Solo entra a un producto SIN movimientos en ese almacén: una corrección posterior es un ajuste, no otra apertura.",
            "Límite: 2 MB y 5 000 filas por archivo (divida el inventario en varios archivos).",
            "Simular primero; aplicar exige la huella. El conteo físico real lo hace el cliente: no se inventan existencias.",
        ] + PIE_CSV,
        "hojas": [{"nombre": "Datos", "columnas": [
            col("codigo", True, "Código del producto", texto=True), col("cantidad", True, "> 0, punto decimal"),
            col("costo_unitario", True, ">= 0, punto decimal, hasta 4 decimales"),
        ], "ejemplos": [["EJEMPLO-0001", "", ""]]}],
        "listas": {},
    },
    # 10 ---------------------------------------------------------------------------------
    {
        "archivo": "10-saldos-iniciales-clientes.xlsx",
        "titulo": "Saldos iniciales de clientes: cartera por cobrar y saldos a favor (FIN) — IMPORTABLE",
        "importable": True,
        "codigo": "fin",
        "instrucciones": [
            "Para qué: cargar lo que cada cliente debe (cargo) o tiene a favor (favor) a la fecha de corte del sistema anterior.",
            "Orden: paso 12 de la guía. Antes: clientes importados (la columna «cliente» es su clave_externa) y líneas de crédito.",
            "Pantalla: Crédito > Saldos iniciales. Se indica la FECHA DE CORTE (no puede ser futura) y, opcional, totales de control.",
            "Encabezado EXACTO (las 7 columnas, ninguna más): cliente,tipo,referencia,fecha_documento,vence,saldo,observaciones.",
            "cliente: clave externa de un cliente identificado (no el público en general). Hasta 50.",
            "tipo: cargo o favor. referencia: hasta 40; no se repite por cliente y tipo.",
            "cargo: fecha_documento y vence obligatorias (AAAA-MM-DD); el documento no posterior al corte; vence no anterior al documento.",
            "favor: fecha_documento y vence deben ir VACÍAS.",
            "saldo > 0, punto decimal, hasta 2 decimales. observaciones hasta 200.",
            "Límite: 5 MB y 5 000 filas. Simular primero. Una carga aplicada se puede revertir (con motivo) mientras no tenga abonos.",
            "Solo clientes: el sistema NO tiene carga de saldos iniciales de proveedores (por pagar).",
        ] + PIE_CSV,
        "hojas": [{"nombre": "Datos", "columnas": [
            col("cliente", True, "clave_externa del cliente", texto=True), col("tipo", True, "cargo o favor", "tipos_saldo"),
            col("referencia", True, "Folio del documento anterior (hasta 40)", texto=True),
            col("fecha_documento", False, "AAAA-MM-DD; obligatoria en cargo, vacía en favor", texto=True),
            col("vence", False, "AAAA-MM-DD; obligatoria en cargo, vacía en favor", texto=True),
            col("saldo", True, "> 0, punto decimal, 2 decimales"), col("observaciones", False, "Hasta 200"),
        ], "ejemplos": [["EJEMPLO-CLI-001", "cargo", "EJEMPLO-F-1", "2026-01-01", "2026-01-31", "", "EJEMPLO"]]}],
        "listas": {"tipos_saldo": ["cargo", "favor"]},
    },
    # 11 ---------------------------------------------------------------------------------
    {
        "archivo": "11-lineas-de-credito.xlsx",
        "titulo": "Líneas de crédito de clientes (FIN)",
        "importable": False,
        "instrucciones": [
            "Para qué: sin línea activa un cliente puede abonar pero NO comprar a crédito.",
            "Orden: paso 12 de la guía, antes de los saldos iniciales (la carga avisa si falta la línea o se excede el límite).",
            "Pantalla: Crédito > Crédito de clientes (ficha del cliente).",
            "Campos: límite (importe), días de plazo, estado. Límites y plazos los decide el cliente: no los invente.",
            "Parámetro relacionado: «fin.dias_gracia» (días tras el vencimiento antes de bloquear; 0 por omisión).",
        ] + PIE_CAPTURA,
        "hojas": [{"nombre": "Datos", "columnas": [
            col("cliente", True, "clave_externa del cliente", texto=True), col("limite", True, "Importe, punto decimal"),
            col("dias_plazo", True, "Días de crédito"), col("estado", True, "activa o cancelada", "estados_linea"),
        ], "ejemplos": [["EJEMPLO-CLI-001", "", "", "activa"]]}],
        "listas": {"estados_linea": ["activa", "cancelada"]},
    },
    # 12 ---------------------------------------------------------------------------------
    {
        "archivo": "12-catalogo-automotriz-paquete.xlsx",
        "titulo": "Catálogo automotriz: vehículos, partes, aplicaciones y referencias (AUT) — IMPORTABLE como paquete ZIP",
        "importable": True,
        "codigo": "aut",
        "instrucciones": [
            "Para qué: compatibilidades (solo por tabla de aplicaciones), referencias cruzadas, sinónimos y vínculo parte-producto.",
            "Orden: paso 14 de la guía. Antes: el catálogo comercial (las secciones vinculos y numerosAlternos citan el código del concepto).",
            "Pantalla: Catálogo automotriz > Versiones del catálogo: se sube el paquete, se valida y se ACTIVA (o se descarta).",
            "FORMATO DISTINTO A LOS DEMÁS: un archivo .zip con un CSV por hoja; el nombre de cada CSV es el nombre EXACTO de la hoja",
            "  (marcas.csv, modelos.csv, configuraciones.csv, tiposParte.csv, partes.csv, aplicaciones.csv, referenciasCruzadas.csv,",
            "  sinonimos.csv, vinculos.csv, numerosAlternos.csv), sin carpetas dentro del ZIP. Solo las secciones que se usen.",
            "  Cada CSV: UTF-8 estricto (guardar como «CSV UTF-8»), separador COMA obligatorio (no punto y coma), con encabezado.",
            "  Los encabezados distinguen mayúsculas (tiposParte, numeroParte...).",
            "Límites: 10 MB comprimido, 30 MB descomprimido, 20 archivos, celdas de hasta 1 000 caracteres; 5 000 filas en línea y",
            "  hasta 200 000 en segundo plano.",
            "Valores cerrados (hoja Listas): nivel categoria|grupo|tipo; posicion delantera|trasera|noAplica;",
            "  lado izquierdo|derecho|ambos|noAplica; tipo de referencia equivalente|sustitucion; tipoOpcion original|equivalente|generica;",
            "  dependeDeMotor true|false; anio 1900 a 2100; region vacía = MX.",
            "Motor obligatorio en la aplicación si el tipo de parte depende del motor. Fuente obligatoria en aplicaciones y referencias.",
            "NUNCA inventar compatibilidades: la fuente (catálogo del fabricante, etc.) es obligatoria y la da el cliente.",
            "Borre las filas de EJEMPLO antes de guardar cada CSV. Columnas obligatorias en naranja, opcionales en azul.",
        ],
        "hojas": [
            {"nombre": seccion, "columnas": [col(c, True, "Obligatoria", texto=True) for c in obl] + [col(c, False, "Opcional", texto=True) for c in opc],
             "ejemplos": []}
            for seccion, (obl, opc) in AUT_ESPERADO.items()
        ],
        "listas": {"nivel": ["categoria", "grupo", "tipo"], "posicion": ["delantera", "trasera", "noAplica"],
                   "lado": ["izquierdo", "derecho", "ambos", "noAplica"], "tipo_referencia": ["equivalente", "sustitucion"],
                   "tipoOpcion": ["original", "equivalente", "generica"], "dependeDeMotor": ["true", "false"]},
    },
    # 13 ---------------------------------------------------------------------------------
    {
        "archivo": "13-taller-tecnicos-bahias.xlsx",
        "titulo": "Taller: técnicos, bahías y parámetros (TAL)",
        "importable": False,
        "instrucciones": [
            "Para qué: asignar órdenes a técnicos y bahías; presupuestos y garantías usan parámetros propios.",
            "AVISO: la pantalla de Taller está APAGADA en una instalación limpia (bandera «taller»); encenderla es decisión aparte.",
            "Orden: paso 15 de la guía. Antes: usuarios (cada técnico es un usuario), tipos de unidad (Clientes > Clasificaciones), almacén y conceptos de servicio.",
            "Pantallas: Taller > Técnicos y bahías; Taller > Configuración (listas de verificación, campos de recepción por tipo de unidad).",
            "Parámetros (Administración > Parámetros): tal.presupuesto_vigencia_dias (sin él no se envía presupuesto), tal.almacen_surtido,",
            "  tal.concepto_mano_obra_libre, tal.concepto_diagnostico, tal.garantia_* . Los valores los decide el cliente.",
        ] + PIE_CAPTURA,
        "hojas": [
            {"nombre": "Tecnicos", "columnas": [
                col("nombre_acceso", True, "Usuario del técnico (plantilla 04)", texto=True), col("especialidades", False, "Texto libre"),
            ], "ejemplos": [["ejemplo.mecanico", "EJEMPLO frenos"]]},
            {"nombre": "Bahias", "columnas": [
                col("codigo", True, "Código de la bahía", texto=True), col("nombre", True, "Nombre visible"),
                col("tipos_unidad", False, "Claves de tipos de unidad que admite, separadas por |", texto=True),
            ], "ejemplos": [["EJEMPLO-B1", "EJEMPLO Bahía 1", ""]]},
        ],
        "listas": {},
    },
    # 14 ---------------------------------------------------------------------------------
    {
        "archivo": "14-datos-fiscales-para-el-contador.xlsx",
        "titulo": "Configuración fiscal (FIS) — para entrega del contador",
        "importable": False,
        "instrucciones": [
            "Para qué: emitir CFDI. AVISO: la facturación está APAGADA (bandera «fis») y el PAC NO está elegido: no se timbra todavía.",
            "Sin datos fiscales válidos la venta no se bloquea: va a la factura global (BR-FIS-001).",
            "Orden: paso 16 de la guía (al final; no bloquea vender).",
            "Pantalla: Administración > Configuración fiscal (visible solo con la bandera «fis»). Claves del SAT ya cargadas por el instalador modo 2.",
            "Lo llena el CONTADOR del cliente. No se escriben aquí contraseñas, llaves privadas ni certificados (.key/.cer):",
            "  se cargan directamente en la pantalla, en el servidor.",
        ] + PIE_CAPTURA,
        "hojas": [
            {"nombre": "Emisor", "columnas": [
                col("rfc", True, "RFC del emisor (lo da el contador)", texto=True), col("nombre", True, "Nombre fiscal"),
                col("regimen_fiscal", True, "Clave de régimen del catálogo SAT", texto=True),
                col("codigo_postal_sucursal", True, "CP del lugar de expedición", texto=True),
            ], "ejemplos": [["EJEMPLO", "EJEMPLO nombre fiscal", "", ""]]},
            {"nombre": "ClavesSat", "columnas": [
                col("alcance", True, "categoria o concepto", "alcance_clave"),
                col("clave_categoria_o_codigo", True, "Clave de categoría o código del concepto", texto=True),
                col("clave_producto_sat", True, "ClaveProdServ", texto=True), col("clave_unidad_sat", True, "ClaveUnidad", texto=True),
                col("objeto_impuesto", True, "ObjetoImp", texto=True),
            ], "ejemplos": [["categoria", "EJEMPLO-FRENOS", "", "", ""]]},
            {"nombre": "Equivalencias", "columnas": [
                col("que", True, "unidad, impuesto o forma_pago", "que_equivalencia"),
                col("clave_en_sistema", True, "Clave en la plataforma", texto=True), col("clave_sat", True, "Clave SAT", texto=True),
            ], "ejemplos": [["unidad", "EJEMPLO-PZA", ""]]},
        ],
        "listas": {"alcance_clave": ["categoria", "concepto"], "que_equivalencia": ["unidad", "impuesto", "forma_pago"]},
    },
]


# ---------------------------------------------------------------- escritura
def ajustar_ancho(hoja, columnas):
    for i, c in enumerate(columnas, start=1):
        hoja.column_dimensions[get_column_letter(i)].width = max(14, min(40, len(c["nombre"]) + 4))


def escribir_hoja_datos(libro, definicion, listas_nombres):
    hoja = libro.create_sheet(definicion["nombre"])
    columnas = definicion["columnas"]
    for i, c in enumerate(columnas, start=1):
        celda = hoja.cell(row=1, column=i, value=c["nombre"])
        celda.font = NEGRITA
        celda.fill = OBLIGATORIA if c["obligatoria"] else OPCIONAL
        celda.comment = Comment(("OBLIGATORIA. " if c["obligatoria"] else "Opcional. ") + c["descripcion"], "plantilla")
        letra = get_column_letter(i)
        if c["texto"]:
            for fila in range(2, FILAS_CON_VALIDACION + 1):
                hoja.cell(row=fila, column=i).number_format = "@"
        if c["lista"]:
            valores = listas_nombres[c["lista"]]
            dv = DataValidation(type="list", formula1=f"=Listas!${valores[0]}${valores[1]}:${valores[0]}${valores[2]}", allow_blank=True)
            dv.error = "Valor fuera de la lista permitida (hoja Listas)."
            dv.errorTitle = "Valor no permitido"
            hoja.add_data_validation(dv)
            dv.add(f"{letra}2:{letra}{FILAS_CON_VALIDACION}")
    for r, ejemplo in enumerate(definicion["ejemplos"], start=2):
        for i, valor in enumerate(ejemplo, start=1):
            celda = hoja.cell(row=r, column=i, value=valor if valor != "" else None)
            celda.font = GRIS
    hoja.freeze_panes = "A2"
    ajustar_ancho(hoja, columnas)
    return hoja


def escribir(plantilla):
    libro = Workbook()
    inst = libro.active
    inst.title = "Instrucciones"
    inst["A1"] = plantilla["titulo"]
    inst["A1"].font = TITULO
    inst["A2"] = ("IMPORTABLE HOY: sí (ver formato abajo)." if plantilla["importable"]
                  else "PARA CAPTURA/ENTREGA DEL CLIENTE: el sistema aún no la importa.")
    inst["A2"].font = AVISO
    inst["A3"] = "Columnas: naranja = obligatoria, azul = opcional (comentario en cada encabezado). Fila gris en cursiva = EJEMPLO inventado: bórrela."
    for n, linea in enumerate(plantilla["instrucciones"], start=5):
        inst.cell(row=n, column=1, value=linea).alignment = Alignment(wrap_text=False)
    inst.column_dimensions["A"].width = 140

    # Listas primero en memoria para conocer sus rangos.
    listas = libro.create_sheet("Listas")
    rangos = {}
    for i, (nombre, valores) in enumerate(plantilla["listas"].items(), start=1):
        letra = get_column_letter(i)
        listas.cell(row=1, column=i, value=nombre).font = NEGRITA
        for j, v in enumerate(valores, start=2):
            listas.cell(row=j, column=i, value=v)
        rangos[nombre] = (letra, 2, len(valores) + 1)
        listas.column_dimensions[letra].width = 28
    if not plantilla["listas"]:
        listas["A1"] = "Esta plantilla no tiene listas cerradas."

    # Ejemplos de AUT (inventados, solo para mostrar la forma).
    if plantilla.get("codigo") == "aut":
        ejemplos = {
            "marcas": [["EJEMPLO-MV", "EJEMPLO Marca de vehículo"]],
            "modelos": [["EJEMPLO-MV", "EJEMPLO-MOD", "EJEMPLO Modelo"]],
            "configuraciones": [["EJEMPLO-MV", "EJEMPLO-MOD", "2020", "EJEMPLO-MOTOR", ""]],
            "tiposParte": [["EJEMPLO-TIPO", "EJEMPLO Tipo de parte", "tipo", "", "true"]],
            "partes": [["EJEMPLO-NP-1", "EJEMPLO-TIPO", "", ""]],
            "aplicaciones": [["EJEMPLO-NP-1", "EJEMPLO-MV", "EJEMPLO-MOD", "2020", "delantera", "ambos", "EJEMPLO fuente", "", "EJEMPLO-MOTOR", "", ""]],
            "referenciasCruzadas": [["EJEMPLO-NP-1", "EJEMPLO-NP-2", "equivalente", "EJEMPLO fuente", ""]],
            "sinonimos": [["EJEMPLO termino", "EJEMPLO-TIPO", "", ""]],
            "vinculos": [["EJEMPLO-0001", "EJEMPLO-NP-1", "original", ""]],
            "numerosAlternos": [["EJEMPLO-0001", "EJEMPLO-ALT-1"]],
        }
        mapa_listas = {"nivel": "nivel", "posicion": "posicion", "lado": "lado", "tipoOpcion": "tipoOpcion", "dependeDeMotor": "dependeDeMotor"}
        for h in plantilla["hojas"]:
            h["ejemplos"] = ejemplos[h["nombre"]]
            for c in h["columnas"]:
                if c["nombre"] in mapa_listas:
                    c["lista"] = mapa_listas[c["nombre"]]
                if h["nombre"] == "referenciasCruzadas" and c["nombre"] == "tipo":
                    c["lista"] = "tipo_referencia"

    for h in plantilla["hojas"]:
        escribir_hoja_datos(libro, h, rangos)
    libro.move_sheet("Listas", offset=len(libro.sheetnames))
    destino = AQUI / plantilla["archivo"]
    libro.save(destino)
    return destino


def verificar(plantilla, ruta):
    libro = load_workbook(ruta)
    assert libro.sheetnames[0] == "Instrucciones" and libro.sheetnames[-1] == "Listas", libro.sheetnames
    for h in plantilla["hojas"]:
        hoja = libro[h["nombre"]]
        encabezado = [c.value for c in hoja[1] if c.value is not None]
        declarado = [c["nombre"] for c in h["columnas"]]
        assert encabezado == declarado, (ruta.name, h["nombre"], encabezado)
        codigo = plantilla.get("codigo")
        if codigo in CODIGO:
            assert encabezado == CODIGO[codigo], (ruta.name, "no coincide con el importador", encabezado)
        if codigo == "aut":
            obl, opc = AUT[h["nombre"]]
            assert encabezado == obl + opc, (ruta.name, h["nombre"], encabezado)
        for fila in hoja.iter_rows(min_row=2, max_row=1 + len(h["ejemplos"]), values_only=True):
            assert any(isinstance(v, str) and "EJEMPLO" in v.upper() for v in fila if v), (ruta.name, "fila de ejemplo sin la palabra EJEMPLO")
    return len(plantilla["hojas"])


def main():
    if len(PLANTILLAS) > 15:
        sys.exit("Más de 15 plantillas: agrupe.")
    for p in PLANTILLAS:
        ruta = escribir(p)
        hojas = verificar(p, ruta)
        estado = "importable" if p["importable"] else "captura"
        print(f"OK  {ruta.name:50s} {estado:10s} hojas de datos: {hojas}")
    print("Encabezados verificados contra el código:", ", ".join(f"{k}={len(v)} columnas" for k, v in CODIGO.items()), f", aut={len(AUT)} secciones")


if __name__ == "__main__":
    main()
