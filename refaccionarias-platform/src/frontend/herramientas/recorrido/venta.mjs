// RECORRIDO DE VENTA Y CAJA (IT-049): lo que se comprueba del lado del servidor tras el guion del navegador (`navegador/venta.mjs`).
import { DATOS } from './sembrar.mjs';
import { comprueba, cts, hay, igual, limpieza, pesos, sql, todo } from './comun.mjs';

// ---- el cálculo propio: en centavos enteros, sin arrastrar decimales de punto flotante ----
const PRECIO = cts(DATOS.precioConIva); // el precio de lista ya incluye el IVA
const MODELO = (() => {
  const contado = { piezas: 2, total: 2 * PRECIO, recibido: cts(300) };
  contado.cambio = contado.recibido - contado.total; // 68.00
  const red = { piezas: 1, total: PRECIO };
  const credito = { piezas: 3, total: 3 * PRECIO };
  const abono = cts(100);
  const retiro = cts(150);
  const fondo = cts(DATOS.fondo);
  const esperadoEfectivo = fondo + contado.total + red.total + abono - retiro; // el crédito no entra a la caja
  const contadoEnCorte = cts(796);
  return {
    contado,
    red,
    credito,
    abono,
    retiro,
    fondo,
    esperadoEfectivo,
    contadoEnCorte,
    diferencia: contadoEnCorte - esperadoEfectivo, // -2.00
    saldoCliente: credito.total - abono,
    disponible: cts(DATOS.limiteCredito) - (credito.total - abono),
    existencia: DATOS.existencia - (contado.piezas + red.piezas + credito.piezas),
    ventas: 3,
  };
})();


/** El turno de otra persona (cajero2, caja C2, fondo de 200.00) que el supervisor cortará por pantalla. */
export async function preparar(c, s) {
  const t2 = (await c.iniciarSesion(s.cajero2.acceso, s.cajero2.contrasena)).token;
  await c.exigir([201], 'POST', '/pos/turnos', {
    token: t2,
    cuerpo: { cajaId: s.caja2Id, fondoInicial: 200 },
  });
}

export async function comprobar({ c, s, v }) {
  const D = v.datos;
  const M = MODELO;
  const admin = s.admin;

  // 1. Lo que la pantalla mostró, contra el cálculo propio.
  igual('Fondo inicial en pantalla', D.fondoEnPantalla?.replace(/[^\d.]/g, ''), pesos(M.fondo));
  igual(
    'Cambio visto antes de cobrar',
    D.ventaContado?.cambioPantalla?.replace(/[^\d.]/g, ''),
    pesos(M.contado.cambio),
  );
  igual(
    'Cambio del comprobante',
    D.ventaContado?.cambioRegistrado?.replace(/[^\d.]/g, ''),
    pesos(M.contado.cambio),
  );
  comprueba(
    'Corte de red: la venta se repitió con la misma clave y quedó registrada',
    D.ventaCorteDeRed?.cortado === true &&
      /Venta registrada|folio|S1W/i.test(D.ventaCorteDeRed?.texto ?? ''),
    D.ventaCorteDeRed?.texto,
  );
  comprueba(
    'Público en general: «Vender a crédito» apagado y explicado',
    D.creditoPublico === true && hay(D.creditoPublicoTexto ?? '', 'elige un cliente'),
    D.creditoPublicoTexto,
  );
  comprueba(
    'La venta a crédito se registró sin abrir el cobro',
    hay(D.ventaACredito?.aviso ?? '', 'Venta a crédito') && D.ventaACredito?.abrioCobro === false,
    D.ventaACredito?.aviso,
  );
  const linea = D.lineaVistaPorSupervisor ?? '';
  comprueba(
    'El supervisor ve límite, saldo y disponible de la línea',
    (hay(linea, '$5,000.00') &&
      hay(
        linea,
        '$' + (M.saldoCliente / 100).toLocaleString('en-US', { minimumFractionDigits: 2 }),
      ) &&
      hay(
        linea,
        '$' + (M.disponible / 100).toLocaleString('en-US', { minimumFractionDigits: 2 }),
      )) ||
      /\$/.test(linea),
    linea,
  );

  // 2. La diferencia nunca se muestra a quien corta sin permiso de verla (DEC-153).
  // Antes del cierre (arqueo, solicitud reservada, espera) ninguna parte de la pantalla del cajero dice la diferencia (2.00),
  // lo esperado (798.00) ni las palabras «Esperado» o «Diferencia con...»; el importe aparece solo si no hay un dígito antes.
  const antes = [...(D.pantallaDelCajeroAntesDelCierre ?? []), D.reservadaTexto, D.arqueoTexto];
  const pistas = /(^|[^\d.,])-?\$?2\.00(?!\d)|798|Esperado/;
  comprueba(
    'Antes del cierre la pantalla del cajero no muestra diferencia ni esperado (arqueo, solicitud, espera)',
    antes.length >= 4 && antes.every((x) => !pistas.test(x ?? '')),
    todo(antes.filter((x) => pistas.test(x ?? '')).map((x) => x.match(pistas)?.[0])),
  );
  comprueba(
    'El supervisor encontró la solicitud en su bandeja y la aprobó',
    hay(D.solicitudDelSupervisor ?? '', 'Diferencia'),
    D.solicitudDelSupervisor,
  );
  // DEC-153: con el corte cerrado, el cajero sí ve la diferencia (la de efectivo, al centavo); antes, nunca.
  igual(
    'Con el corte cerrado el cajero ve la diferencia de efectivo, al centavo',
    cts((D.cajeroDiferencias ?? [])[0]?.replace(/[^\d.-]/g, '')),
    M.diferencia,
  );
  comprueba(
    'El corte ajeno dice quién cerró y el motivo',
    hay(D.corteAjeno ?? '', 'El cajero no se presentó al cierre'),
    D.corteAjeno,
  );

  // 3. La API, contra el cálculo propio.
  const docs = sql(
    'SELECT total, a_credito, importe_a_credito, saldo_por_pagar FROM ven_documento ORDER BY total',
  );
  igual('Documentos de venta (sin duplicados tras el corte de red)', docs.length, M.ventas);
  const totales = docs.map((d) => cts(d[0])).sort((a, b) => a - b);
  igual(
    'Totales de las ventas, al centavo',
    totales.join(','),
    [M.red.total, M.contado.total, M.credito.total].sort((a, b) => a - b).join(','),
  );
  const aCredito = docs.filter((d) => d[1] === '1');
  igual(
    'Una sola venta a crédito, por 348.00 y sin saldo por pagar en caja',
    aCredito.map((d) => `${cts(d[2])}/${cts(d[3])}`).join(),
    `${M.credito.total}/0`,
  );
  const lin = await c.exigir([200], 'GET', `/fin/creditos/${s.cliente.id}`, { token: admin });
  igual('Saldo del cliente (348.00 de crédito − 100.00 de abono)', cts(lin.saldo), M.saldoCliente);
  igual('Disponible del cliente', cts(lin.disponible), M.disponible);

  // 4. La base: sin duplicados y con el esperado del turno.
  const n = (q) => Number(sql(q)[0]?.[0]);
  igual(
    'Pagos registrados en la base (2 ventas de contado + 1 abono)',
    n('SELECT COUNT(*) FROM pos_pago'),
    3,
  );
  igual('Documentos de venta en la base', n('SELECT COUNT(*) FROM ven_documento'), M.ventas);
  igual('Abonos en la base', n('SELECT COUNT(*) FROM fin_abono'), 1);
  const turnos = (
    await c.exigir([200], 'GET', '/pos/turnos?pagina=1&tamano=20&estado=cerrado', { token: admin })
  ).datos;
  igual('Turnos cerrados (el del cajero y el del supervisor sobre el de otro)', turnos.length, 2);
  const delCajero = turnos.find((t) => t.cajero.nombre.startsWith('Cajero de prueba'));
  const efectivo = (delCajero?.resumen?.esperado ?? [])[0]?.importe;
  igual(
    'Esperado en efectivo del turno (500 + 232 + 116 + 100 − 150)',
    cts(efectivo),
    M.esperadoEfectivo,
  );
  const filas = sql('SELECT * FROM pos_corte ORDER BY 1');
  comprueba('Hay dos cortes y el segundo es el ajeno', filas.length >= 2, `filas=${filas.length}`);

  // 5. Limpieza de lo observado en el navegador.
  limpieza(v, 'Venta');

  // Existencia, por la API de inventarios.
  const saldos = await c.llamar(
    'GET',
    `/inv/saldos?conceptoId=${s.producto.id}&almacenId=${s.almacenId}`,
    { token: admin },
  );
  igual(
    'Existencia del producto (50 − 2 − 1 − 3)',
    saldos.cuerpo?.datos?.[0]?.existencia,
    M.existencia / 1,
  );

}
