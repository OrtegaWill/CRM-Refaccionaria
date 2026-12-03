// RECORRIDO «TIENDA» (IT-062): una instalación vacía con solo el primer administrador, preparada y usada SOLO con la pantalla.
// El guion del navegador (`navegador/tienda.mjs`) hace todo: usuarios, almacén, lista, impuesto, unidad, productos, precios, parámetros,
// formas de pago, motivos, caja, existencias por archivo, turno, venta en efectivo y con tarjeta, devolución y corte. Aquí no se llama a la
// API para configurar nada: `preparar` solo entrega la contraseña temporal del administrador y `comprobar` LEE la base.
import { comprueba, igual, limpieza, sql } from './comun.mjs';

/** Ninguna siembra por API: el guion recibe la contraseña temporal del primer administrador (inventada, solo en memoria). */
export async function preparar(_c, _s, { estado }) {
  return { admin: { acceso: 'admin', contrasenaTemporal: estado.contrasenaTemporal } };
}

const n = (q) => Number(sql(q)[0]?.[0]);

export async function comprobar({ v }) {
  const D = v.datos;
  igual(
    'Documentos de venta (efectivo, tarjeta y la cancelada)',
    n('SELECT COUNT(*) FROM ven_documento'),
    3,
  );
  // Efectivo de la venta 1, efectivo y terminal de la venta mixta, el reembolso de la devolución, y el cobro y el
  // reembolso de la venta cancelada (los reembolsos, en negativo).
  igual('Pagos registrados', n('SELECT COUNT(*) FROM pos_pago'), 6);
  igual('Cancelaciones registradas', n('SELECT COUNT(*) FROM ven_cancelacion'), 1);
  comprueba(
    'La cancelación reembolsó 348.00 en caja',
    /348\.00/.test(D.reembolsado ?? ''),
    String(D.reembolsado),
  );
  comprueba(
    'El panel de devolución no muestra nombres internos',
    D.nombresInternos === false && /plazo/.test(D.avisoPlazo ?? ''),
    String(D.avisoPlazo),
  );
  igual('Devoluciones registradas', n('SELECT COUNT(*) FROM ven_devolucion'), 1);
  comprueba(
    'Los motivos creados en pantalla sirvieron para devolver y cancelar',
    n("SELECT COUNT(*) FROM core_motivo WHERE clave IN ('CAN','DEV')") === 2,
  );
  comprueba('Un turno cerrado por corte', n('SELECT COUNT(*) FROM pos_corte') >= 1);
  igual(
    'Existencia de BAL-001 al final en pantalla (50 - 3 + 1 devuelta = 48)',
    D.existenciaFinal,
    D.existenciaEsperada,
  );
  comprueba(
    'El efectivo capturado no se borró al pasar a tarjeta',
    D.efectivoConservado === true,
    String(D.efectivoTexto),
  );
  comprueba(
    'Ningún identificador interno en los selectores',
    D.identificadoresVisibles === 0,
    String(D.identificadoresVisibles),
  );
  comprueba('El aviso «Falta para poder vender» desapareció al terminar', D.avisoFinal === false);
  comprueba('El aviso «Falta para poder vender» se vio al inicio', D.avisoInicial === true);
  limpieza(v, 'tienda');
}
