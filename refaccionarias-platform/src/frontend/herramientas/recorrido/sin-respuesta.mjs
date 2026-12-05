// RECORRIDO «SIN RESPUESTA» (IT-305; DEC-214, opción B1 y condiciones C1 a C4; condición C6 del acta OLA-POS-NOCHE): cobro de un
// abono y reversa de un abono cuya respuesta se pierde. Preparación y comprobaciones del lado del servidor; el guion está en
// `navegador/sin-respuesta.mjs`. Cajeros, caja R1, producto y cliente propios; datos inventados.
import { randomUUID } from 'node:crypto';
import { DATOS, usuarioConOrigen } from './sembrar.mjs';
import { comprueba, cts, igual, limpieza, todo } from './comun.mjs';

const CLIENTE = 'Fletes Inventados SA';
/** Abonos que el guion captura por pantalla (importes distintos, para reconocerlos). */
const COBRADOS = [11, 12, 13, 14, 15];
/** Abonos que nacen por la API para revertirlos por pantalla. */
const A_REVERTIR = [21, 22, 23, 24, 25, 26];

export async function preparar(c, s) {
  const t = s.admin;
  const cajero = await usuarioConOrigen(c, s, 'Cajero', 'cajsr1', 'Cajero sin respuesta');
  const caja = await c.exigir([201], 'POST', '/pos/cajas', {
    token: t,
    cuerpo: { clave: 'R1', nombre: 'Caja sin respuesta' },
  });
  await c.exigir([201], 'POST', '/core/catalogos/motivos', {
    token: t,
    cuerpo: { clave: 'REVSR', descripcion: 'Reversa de prueba', tipo: 'reversaAbono' },
  });
  const producto = await c.exigir([201], 'POST', '/cat/conceptos', {
    token: t,
    cuerpo: {
      tipo: 'producto',
      codigo: 'SR-001',
      nombre: 'Maza de prueba',
      unidadMedidaId: s.unidadId,
      impuestoIds: [s.ivaId],
    },
  });
  await c.exigir([201], 'POST', '/cat/precios', {
    token: t,
    cuerpo: { conceptoId: producto.id, listaPrecioId: s.listaId, importe: DATOS.precioConIva },
  });
  await c.exigir([201], 'POST', '/inv/movimientos', {
    token: t,
    cuerpo: {
      tipo: 'entrada_ajuste',
      conceptoId: producto.id,
      almacenId: s.almacenId,
      cantidad: 20,
      costoUnitario: DATOS.costo,
      motivoId: s.motivoInvId,
      observaciones: 'Existencia inicial del recorrido sin respuesta',
    },
  });
  const cliente = await c.exigir([201], 'POST', '/ter/terceros', {
    token: t,
    cuerpo: { tipoPersona: 'moral', nombre: CLIENTE, roles: ['cliente'], confirmaDistinto: true },
  });
  await c.exigir([200, 201], 'PUT', `/fin/creditos/${cliente.id}`, {
    token: t,
    cuerpo: { limite: DATOS.limiteCredito, diasPlazo: DATOS.diasPlazo },
  });
  const tc = (await c.iniciarSesion(cajero.acceso, cajero.contrasena)).token;
  await c.exigir([201], 'POST', '/pos/turnos', {
    token: tc,
    cuerpo: { cajaId: caja.id, fondoInicial: DATOS.fondo },
  });
  await c.exigir([201], 'POST', '/ven/documentos', {
    token: tc,
    cuerpo: {
      documentoId: randomUUID(),
      clienteId: cliente.id,
      lineas: [{ lineaId: randomUUID(), conceptoId: producto.id, cantidad: 10 }],
      totalEsperado: 10 * DATOS.precioConIva,
      aCredito: true,
    },
  });
  const formas = (
    await c.exigir([200], 'GET', '/core/catalogos/formas-pago?pagina=1&tamano=50', { token: t })
  ).datos;
  const efectivo = formas.find((f) => f.tipo === 'efectivo').clave;
  const reversibles = [];
  for (const importe of A_REVERTIR) {
    const abonoId = randomUUID();
    await c.exigir([201], 'POST', '/pos/cobros', {
      token: tc,
      cuerpo: {
        documentoTipo: 'fin.abono',
        documentoId: abonoId,
        pagos: [{ pagoId: randomUUID(), formaPagoId: efectivo, importe }],
        abono: { terceroId: cliente.id, excedente: 'saldoFavor' },
      },
    });
    const a = await c.exigir([200], 'GET', `/fin/abonos/${abonoId}`, { token: t });
    reversibles.push({ id: abonoId, folio: a.folio, importe });
  }
  return { cajeroSr: cajero, clienteSr: { id: cliente.id, nombre: CLIENTE }, reversibles };
}

export async function comprobar({ c, s, v, extra }) {
  const D = v.datos;
  for (const x of D.casos ?? [])
    comprueba(`Sin respuesta · ${x.nombre}`, x.ok, x.ok ? '' : x.detalle);
  igual('Sin respuesta: casos recorridos', (D.casos ?? []).length >= 30, true);

  const abonos = (
    await c.exigir([200], 'GET', `/fin/abonos?terceroId=${extra.clienteSr.id}&pagina=1&tamano=50`, {
      token: s.admin,
    })
  ).datos;
  const de = (importe) => abonos.filter((a) => cts(a.importe) === cts(importe));
  // Cada captura terminó en un solo abono, o en ninguno si se abandonó tras el «no» (14 y 15).
  const esperados = { 11: 1, 12: 1, 13: 1, 14: 0, 15: 0 };
  for (const i of COBRADOS)
    igual(`Sin respuesta: abonos de ${i}.00 en el servidor`, de(i).length, esperados[i]);
  for (const a of extra.reversibles)
    igual(
      `Sin respuesta: estado final del abono de ${a.importe}.00`,
      de(a.importe)[0]?.estado,
      'revertido',
    );
  comprueba(
    'Sin respuesta: no hay abonos de más',
    abonos.length === extra.reversibles.length + 3,
    todo(abonos.map((a) => `${a.importe}/${a.estado}`)),
  );
  // 404, 400 (sonda) y la caída de red son parte del guion: se exige que no haya 4xx de otra clase (se mira en el navegador).
  comprueba(
    'Sin respuesta: ningún 4xx fuera de lo provocado',
    D.raros?.length === 0,
    todo(D.raros),
  );
  limpieza({ ...v, respuestas404: [] }, 'Sin respuesta');
}
