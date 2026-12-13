import { TestBed } from '@angular/core/testing';
import { ConexionServicio } from '@nucleo/conexion/conexion.servicio';
import { violacionesAxe } from '@ui/pruebas/axe';
import { API, asentar, boton, conSesion, escribir, limpiar } from '../../pruebas/aplicacion';
import { ORDEN, TAL, configurarTaller, permisosTal } from './ayudas-de-prueba';
import { EntregaDeLaOrden } from './entrega';

const URL = `${TAL}/ordenes/o-1`;
const LISTA = {
  ...ORDEN,
  estado: 'listaEntrega',
  acciones: ['pasarACredito', 'entregar'],
  version: 20,
};
const PERMISOS = ['tal.orden.consultar', 'tal.orden.entregar', 'tal.importe.consultar'];
const DOCUMENTO = {
  id: 'd-1',
  clase: 'principal',
  folio: 'V-000009',
  estado: 'confirmado',
  aCredito: false,
  total: 1160,
  saldoPorPagar: 300,
};
const PREVIA = {
  estado: 'listaEntrega',
  condicionPago: 'conSaldo',
  saldo: 300,
  documentos: [DOCUMENTO],
  lecturaIngreso: 1200,
  manoObra: { dias: 30, uso: null },
  refaccion: { dias: 90, uso: 5000 },
  lineasConGarantia: ['l-1', 'l-2'],
  version: 20,
};
const PAGADA = {
  ...PREVIA,
  condicionPago: 'pagado',
  saldo: 0,
  documentos: [{ ...DOCUMENTO, saldoPorPagar: 0 }],
  lineasConGarantia: [],
};
const LINEAS = {
  elementos: [
    { lineaId: 'l-1', codigo: 'BAL-1', descripcion: 'Balata', tipo: 'refaccion' },
    { lineaId: 'l-2', codigo: 'MO-1', descripcion: 'Cambio', tipo: 'manoObra' },
  ],
};
const ENTREGADA = {
  entregaId: 'e-1',
  estado: 'entregada',
  condicionPago: 'conSaldo',
  saldoAlEntregar: 300,
  garantias: [
    {
      id: 'g-1',
      lineaId: 'l-1',
      tipo: 'refaccion',
      desde: '2026-12-13',
      vigenteHastaFecha: '2027-03-13',
      vigenteHastaUso: 6300,
    },
  ],
  version: 21,
};
const ERROR = { status: 422, statusText: 'Regla' };
const CONFLICTO = { status: 409, statusText: 'Conflicto' };
const AUTORIZAR = { tipo: 'requiere-autorizacion', solicitudId: 's', accion: 'x' };
const REQUIERE = { status: 428, statusText: 'Autorización' };

async function montar(o: { previa?: object; permisos?: string[]; orden?: object } = {}) {
  const ctl = configurarTaller();
  await conSesion(ctl, permisosTal(...(o.permisos ?? PERMISOS)));
  const f = TestBed.createComponent(EntregaDeLaOrden);
  f.componentRef.setInput('orden', o.orden ?? LISTA);
  const versiones: (number | null)[] = [];
  const cancelados: boolean[] = [];
  let recierres = 0;
  f.componentInstance.cambiada.subscribe((v) => versiones.push(v));
  f.componentInstance.principalCancelado.subscribe((v) => cancelados.push(v));
  f.componentInstance.volverACerrar.subscribe(() => recierres++);
  f.detectChanges();
  await asentar(f);
  const m = {
    f,
    ctl,
    el: f.nativeElement as HTMLElement,
    versiones,
    cancelados,
    recierres: () => recierres,
  };
  await leer(m, o.previa ?? PREVIA);
  return m;
}
type Montada = Awaited<ReturnType<typeof montar>>;

async function leer(m: Pick<Montada, 'f' | 'ctl'>, previa: object) {
  m.ctl.expectOne(`${URL}/entrega`).flush(previa);
  await asentar(m.f);
  m.ctl.expectOne(`${URL}/lineas`).flush(LINEAS);
  await asentar(m.f);
}
const $ = <T extends Element = HTMLButtonElement>(m: Montada, s: string) =>
  m.el.querySelector<T & HTMLElement>(s);
async function pulsar(m: Montada, selector: string) {
  $(m, selector)!.click();
  await asentar(m.f);
}
async function poner(m: Montada, selector: string, valor: string) {
  escribir($(m, selector), valor);
  await asentar(m.f);
}
async function llenar(m: Montada, lectura = '1300') {
  await poner(m, '[data-lectura]', lectura);
  await poner(m, '[data-recibio]', 'Persona Ficticia');
  boton(m.el, 'No firma')!.click();
  await asentar(m.f);
  await poner(m, '[data-motivo]', 'Recoge un tercero');
}
async function entregar(m: Montada) {
  await pulsar(m, '[data-entregar]');
  return m.ctl.expectOne({ url: `${URL}/entregar`, method: 'POST' });
}

describe('Crédito y entrega (IT-569 B; SPEC-TAL-004 §6.1 puntos 7, 8, 10 y 12; BR-TAL-013, BR-TAL-015)', () => {
  afterEach(() => limpiar());

  it('«Faltan $…» con las tres salidas; garantías propuestas fijas sin permiso; axe', async () => {
    const m = await montar();
    expect($(m, '[data-estado-pago]')!.textContent!.trim()).toBe('Faltan $300.00');
    expect($(m, '[data-revisar-cobro]')).not.toBeNull();
    expect($(m, '[data-pasar-a-credito="principal"]')).not.toBeNull();
    expect($(m, '[data-entregar]')!.textContent!.trim()).toBe('Entregar con saldo');
    const dias = $<HTMLInputElement>(m, '[data-garantia="l-1"] [data-dias]')!;
    expect(dias.value).toBe('90');
    expect(dias.disabled).toBe(true);
    expect($<HTMLInputElement>(m, '[data-garantia="l-2"] [data-dias]')!.value).toBe('30');
    expect(await violacionesAxe(m.el)).toEqual([]);
  });

  it('solo «Pagada» sin saldo: sin salidas de cobro; a crédito y sin cobro con su texto', async () => {
    const m = await montar({ previa: PAGADA });
    expect($(m, '[data-estado-pago]')!.textContent!.trim()).toBe('Pagada');
    expect($(m, '[data-revisar-cobro],[data-pasar-a-credito]')).toBeNull();
    expect($(m, '[data-entregar]')!.textContent!.trim()).toBe('Entregar la unidad');
    for (const [condicionPago, texto] of [
      ['credito', 'A crédito'],
      ['sinCobro', 'Sin cobro'],
    ]) {
      await pulsar(m, '[data-actualizar-entrega]');
      await leer(m, { ...PAGADA, condicionPago });
      expect($(m, '[data-estado-pago]')!.textContent!.trim()).toBe(texto);
    }
  });

  it('sin tal.importe.consultar no hay importes', async () => {
    const m = await montar({
      permisos: ['tal.orden.consultar', 'tal.orden.entregar'],
      previa: {
        ...PREVIA,
        saldo: undefined,
        documentos: [{ ...DOCUMENTO, total: undefined, saldoPorPagar: undefined }],
      },
    });
    expect(m.el.textContent).not.toContain('$');
    expect($(m, '[data-estado-pago]')!.textContent!.trim()).toBe('Falta pago');
    expect($(m, '[data-pasar-a-credito]')).not.toBeNull();
  });

  it('principal cancelado: no dice pagada ni deja entregar; ofrece «Volver a cerrar»', async () => {
    const m = await montar({
      permisos: [...PERMISOS, 'tal.orden.cerrar'],
      previa: { ...PAGADA, condicionPago: 'documentoCancelado' },
    });
    expect($(m, '[data-estado-pago]')!.textContent).not.toContain('Pagada');
    expect($(m, '[data-entregar],[data-pasar-a-credito]')).toBeNull();
    expect(m.cancelados).toEqual([true]);
    await pulsar(m, '[data-volver-a-cerrar]');
    expect(m.recierres()).toBe(1);
  });

  it('entregar: cuerpo exacto; con saldo pasa por el 428 y repite la misma captura', async () => {
    const m = await montar();
    await llenar(m);
    const p = await entregar(m);
    expect(p.request.headers.get('Idempotency-Key')).toBeTruthy();
    expect(p.request.body).toEqual({
      entregaId: expect.any(String),
      lecturaUsoSalida: 1300,
      recibioNombre: 'Persona Ficticia',
      sinAceptacionMotivo: 'Recoge un tercero',
      garantias: [
        { lineaId: 'l-1', dias: 90, uso: 5000 },
        { lineaId: 'l-2', dias: 30 },
      ],
      version: 20,
    });
    p.flush(AUTORIZAR, REQUIERE);
    await asentar(m.f);
    expect($(m, '[data-esperando-autorizacion]')).not.toBeNull();
    expect($(m, '[data-entregada]')).toBeNull();
    const otra = await entregar(m);
    expect(otra.request.body).toEqual(p.request.body);
    otra.flush(ENTREGADA);
    await asentar(m.f);
    expect(m.versiones).toEqual([21]);
    expect($(m, '[data-entregada]')!.textContent).toContain('con saldo de $300.00');
    expect($(m, '[data-garantias-otorgadas]')!.textContent).toContain('hasta el 13/03/2027');
    expect($(m, '[data-entregar]')).toBeNull();
    expect(await violacionesAxe(m.el)).toEqual([]);
  });

  it('la lectura menor que la de ingreso, con coma o vacía no sale', async () => {
    const m = await montar();
    for (const mala of ['1199.999', '1300,5', '']) {
      await llenar(m, mala);
      await pulsar(m, '[data-entregar]');
      m.ctl.expectNone(`${URL}/entregar`);
      expect($(m, '[data-error-captura]')).not.toBeNull();
    }
    await llenar(m, '1200');
    (await entregar(m)).flush(ENTREGADA);
  });

  it('sin quién recibe o sin firma no sale; con tal.garantia.registrar se cambian', async () => {
    const m = await montar({ permisos: [...PERMISOS, 'tal.garantia.registrar'] });
    await poner(m, '[data-lectura]', '1300');
    await pulsar(m, '[data-entregar]');
    expect($(m, '[data-error-captura]')!.textContent).toContain('quién recibe');
    await poner(m, '[data-recibio]', 'Persona Ficticia');
    await pulsar(m, '[data-entregar]');
    expect($(m, '[data-error-captura]')!.textContent).toContain('firma');
    await llenar(m);
    await poner(m, '[data-garantia="l-1"] [data-dias]', '1.5');
    await pulsar(m, '[data-entregar]');
    m.ctl.expectNone(`${URL}/entregar`);
    await poner(m, '[data-garantia="l-1"] [data-dias]', '15');
    await poner(m, '[data-garantia="l-1"] [data-uso]', '0.3');
    await poner(m, '[data-garantia="l-2"] [data-dias]', '');
    const p = await entregar(m);
    expect(p.request.body.garantias).toEqual([{ lineaId: 'l-1', dias: 15, uso: 0.3 }]);
  });

  it('documento firmado: se sube una vez como tal_orden_firma_entrega y su id va en la entrega', async () => {
    const m = await montar();
    await llenar(m);
    boton(m.el, 'Documento escaneado')!.click();
    await asentar(m.f);
    const entrada = $<HTMLInputElement>(m, '[data-archivo]')!;
    Object.defineProperty(entrada, 'files', {
      value: [new File(['x'], 'firma.pdf', { type: 'application/pdf' })],
    });
    entrada.dispatchEvent(new Event('change'));
    await asentar(m.f);
    await pulsar(m, '[data-entregar]');
    const s = m.ctl.expectOne({ url: `${API}/core/archivos`, method: 'POST' });
    expect((s.request.body as FormData).get('entidad')).toBe('tal_orden_firma_entrega');
    expect((s.request.body as FormData).get('entidadId')).toBe('o-1');
    s.flush({ id: 'ar-1' });
    await asentar(m.f);
    const p = m.ctl.expectOne(`${URL}/entregar`);
    expect(p.request.body.aceptacionArchivoId).toBe('ar-1');
    expect(p.request.body.sinAceptacionMotivo).toBeUndefined();
    p.flush(AUTORIZAR, REQUIERE);
    await asentar(m.f);
    const otra = await entregar(m);
    m.ctl.expectNone(`${API}/core/archivos`);
    expect(otra.request.body).toEqual(p.request.body);
  });

  it('respuesta perdida: se repite el mismo entregaId, cuerpo y clave', async () => {
    const m = await montar();
    await llenar(m);
    const p = await entregar(m);
    p.error(new ProgressEvent('error'), { status: 0 });
    await asentar(m.f);
    expect($(m, '[data-entregar]')!.disabled).toBe(true);
    await pulsar(m, '[data-repetir-envio]');
    const otra = m.ctl.expectOne({ url: `${URL}/entregar`, method: 'POST' });
    expect(otra.request.body).toEqual(p.request.body);
    expect(otra.request.headers.get('Idempotency-Key')).toBe(
      p.request.headers.get('Idempotency-Key'),
    );
  });

  it('409 ya registrada: enseña la entrega hecha', async () => {
    const m = await montar();
    await llenar(m);
    (await entregar(m)).flush(
      { codigo: 'tal.entrega.ya_registrada', entrega: ENTREGADA },
      CONFLICTO,
    );
    await asentar(m.f);
    expect($(m, '[data-entregada]')).not.toBeNull();
    expect($(m, '[data-entregar]')).toBeNull();
    expect(m.versiones).toEqual([null]);
  });

  it('422 de documento cancelado: relee y ofrece el nuevo cierre', async () => {
    const m = await montar({ permisos: [...PERMISOS, 'tal.orden.cerrar'] });
    await llenar(m);
    (await entregar(m)).flush({ codigo: 'tal.entrega.documento_cancelado' }, ERROR);
    await asentar(m.f);
    await leer(m, { ...PREVIA, condicionPago: 'documentoCancelado' });
    expect(m.cancelados).toEqual([false, true]);
    expect($(m, '[data-volver-a-cerrar]')).not.toBeNull();
  });

  it('pasar a crédito: cuerpo exacto, muestra el vencimiento y relee', async () => {
    const m = await montar();
    await pulsar(m, '[data-pasar-a-credito="principal"]');
    const p = m.ctl.expectOne({ url: `${URL}/pasar-a-credito`, method: 'POST' });
    expect(p.request.body).toEqual({ clase: 'principal', version: 20 });
    expect(p.request.headers.get('Idempotency-Key')).toBeTruthy();
    p.flush({
      documentoId: 'd-1',
      importeACredito: 300,
      vence: '2027-01-12',
      saldoPorPagar: 0,
      version: 21,
    });
    await asentar(m.f);
    await leer(m, { ...PAGADA, condicionPago: 'credito', version: 21 });
    expect($(m, '[data-acreditado]')!.textContent).toContain('12/01/2027');
    expect($(m, '[data-estado-pago]')!.textContent!.trim()).toBe('A crédito');
    expect(m.versiones).toEqual([21]);
  });

  it('sin línea de crédito: lo dice y no reenvía', async () => {
    const m = await montar();
    await pulsar(m, '[data-pasar-a-credito="principal"]');
    m.ctl.expectOne(`${URL}/pasar-a-credito`).flush({ codigo: 'fin.credito.sin_linea' }, ERROR);
    await asentar(m.f);
    expect($(m, '[data-error-entrega]')!.textContent).toContain('línea de crédito');
    m.ctl.expectNone(`${URL}/pasar-a-credito`);
  });

  it('sin las acciones del servidor no hay botones de escritura', async () => {
    const m = await montar({ orden: { ...LISTA, acciones: [] } });
    expect($(m, '[data-estado-pago]')).not.toBeNull();
    expect($(m, '[data-entregar],[data-pasar-a-credito],[data-lectura]')).toBeNull();
  });

  it('sin servidor no se entrega ni se pasa a crédito', async () => {
    const m = await montar();
    await llenar(m);
    const p = TestBed.inject(ConexionServicio).verificar();
    m.ctl.expectOne(`${API}/core/salud`).error(new ProgressEvent('error'));
    await p;
    await asentar(m.f);
    expect($(m, '[data-entregar]')!.disabled).toBe(true);
    expect($(m, '[data-pasar-a-credito]')!.disabled).toBe(true);
  });
});
