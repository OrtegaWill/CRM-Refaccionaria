import { TestBed } from '@angular/core/testing';
import { vi } from 'vitest';
import { ConexionServicio } from '@nucleo/conexion/conexion.servicio';
import { CODIFICADOR_DE_FOTOS } from '@nucleo/taller';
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
const GUARDADA = {
  entregaId: 'e-1',
  momento: '2026-12-13T12:00:00Z',
  entrego: { id: 'us-1', nombre: 'Asesor Ficticio' },
  recibioNombre: 'Persona Ficticia',
  lecturaUsoSalida: 1300,
  condicionPago: 'conSaldo',
  saldoAlEntregar: 300,
  aceptacionArchivoId: 'ar-9',
  garantias: ENTREGADA.garantias,
};
const YA_ENTREGADA = { ...PREVIA, estado: 'entregada', version: 21, entrega: GUARDADA };
const ORDEN_ENTREGADA = { ...LISTA, estado: 'entregada', acciones: [], version: 21 };
const FOTOS = `${API}/core/archivos?entidad=tal_orden_entrega&entidadId=o-1`;
const ERROR = { status: 422, statusText: 'Regla' };
const CONFLICTO = { status: 409, statusText: 'Conflicto' };
const AUTORIZAR = { tipo: 'requiere-autorizacion', solicitudId: 's', accion: 'x' };
const REQUIERE = { status: 428, statusText: 'Autorización' };

const CODIFICADOR = {
  decodificar: async () => ({ ancho: 4000, alto: 3000 }),
  aJpeg: async () => new Blob([new Uint8Array([0xff, 0xd8, 0xff, 0xd9])], { type: 'image/jpeg' }),
};
const SUBIDA = { id: 'f-1', nombre: 'a.jpg', tipo: 'image/jpeg', tamano: 4, creadoEn: '' };

async function montar(o: { previa?: object; permisos?: string[]; orden?: object } = {}) {
  const ctl = configurarTaller('o-1', [{ provide: CODIFICADOR_DE_FOTOS, useValue: CODIFICADOR }]);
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

/** Tras entregar se relee lo guardado y después se piden las fotografías. */
async function releerGuardada(m: Montada, guardada: object = GUARDADA) {
  await leer(m, { ...YA_ENTREGADA, entrega: guardada });
  m.ctl.expectOne(FOTOS).flush([]);
  await asentar(m.f);
}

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

async function fotografiar(m: Montada) {
  const campo = $<HTMLInputElement>(m, '[data-fotos]')!;
  Object.defineProperty(campo, 'files', {
    configurable: true,
    value: [new File([new Uint8Array(5)], 'unidad.png', { type: 'image/png' })],
  });
  campo.dispatchEvent(new Event('change'));
  await asentar(m.f);
}
async function montarEntregada(guardada: object = GUARDADA, permisos = PERMISOS) {
  const m = await montar({
    orden: ORDEN_ENTREGADA,
    permisos,
    previa: { ...YA_ENTREGADA, entrega: guardada },
  });
  return m;
}

describe('Entrega guardada y fotografías (IT-574; SPEC-TAL-004 §6.1 punto 12; FR-TAL-048)', () => {
  afterEach(() => limpiar());

  it('entregada: enseña lo guardado, las fotografías y el comprobante, sin volver a entregar; axe', async () => {
    const m = await montarEntregada();
    m.ctl.expectOne(FOTOS).flush([SUBIDA]);
    await asentar(m.f);
    const texto = $(m, '[data-entrega-guardada]')!.textContent!.replace(/\s+/g, ' ');
    for (const parte of ['Asesor Ficticio', 'Persona Ficticia', '13/12/', '1,300'])
      expect(texto).toContain(parte);
    expect($(m, '[data-entregada]')!.textContent).toContain('con saldo de $300.00');
    expect($(m, '[data-garantias-otorgadas]')!.textContent).toContain('BAL-1');
    expect($(m, '[data-fotos-guardadas]')!.textContent).toContain('a.jpg');
    expect(
      $(m, '[data-fotos],[data-entregar],[data-lectura],[data-actualizar-entrega]'),
    ).toBeNull();
    expect($(m, '[data-comprobante-entrega]')).not.toBeNull();
    expect(await violacionesAxe(m.el)).toEqual([]);
  });

  it('con la entrega guardada no se ofrece entregar aunque la orden leída siga «lista»', async () => {
    const m = await montar({ previa: YA_ENTREGADA });
    m.ctl.expectOne(FOTOS).flush([]);
    await asentar(m.f);
    expect($(m, '[data-entregar],[data-pasar-a-credito],[data-lectura],[data-fotos]')).toBeNull();
    expect($(m, '[data-entregada]')).not.toBeNull();
    expect(m.cancelados).toEqual([]);
    expect(m.versiones).toEqual([21]);
  });

  it('sin tal.importe.consultar no sale el saldo aunque viniera; sin firma visible lo dice', async () => {
    const sinArchivo = { ...GUARDADA, aceptacionArchivoId: undefined };
    const m = await montarEntregada(sinArchivo, ['tal.orden.consultar']);
    m.ctl.expectOne(FOTOS).flush([]);
    await asentar(m.f);
    expect(m.el.textContent).not.toContain('$');
    expect($(m, '[data-descargar-firma]')).toBeNull();
    expect($(m, '[data-aceptacion]')!.textContent).toContain('consulta todas las órdenes');
  });

  it('motivo de no firmar; o la firma se descarga con su archivo', async () => {
    const sin = await montarEntregada({
      ...GUARDADA,
      aceptacionArchivoId: undefined,
      sinAceptacionMotivo: 'Recoge un tercero',
    });
    sin.ctl.expectOne(FOTOS).flush([]);
    expect($(sin, '[data-aceptacion]')!.textContent).toContain('No firmó: Recoge un tercero');
    limpiar();
    TestBed.resetTestingModule();
    const crear = vi.fn(() => 'blob:prueba');
    // `URL` es aquí la ruta de la orden: el constructor del navegador se toma de `globalThis`.
    Object.assign(globalThis.URL, { createObjectURL: crear, revokeObjectURL: vi.fn() });
    const m = await montarEntregada();
    m.ctl.expectOne(FOTOS).flush([]);
    await asentar(m.f);
    await pulsar(m, '[data-descargar-firma]');
    m.ctl.expectOne(`${API}/core/archivos/ar-9`).flush(new Blob(['x'], { type: 'image/png' }));
    await asentar(m.f);
    expect(crear).toHaveBeenCalledOnce();
  });

  it('fotografías antes de entregar: entidad tal_orden_entrega; lo no subido sobrevive a la entrega', async () => {
    const m = await montar();
    await fotografiar(m);
    const s = m.ctl.expectOne({ url: `${API}/core/archivos`, method: 'POST' });
    expect((s.request.body as FormData).get('entidad')).toBe('tal_orden_entrega');
    expect((s.request.body as FormData).get('entidadId')).toBe('o-1');
    s.error(new ProgressEvent('error'), { status: 0 });
    await asentar(m.f);
    expect(m.f.componentInstance.fotosSinSubir()).toBe(1);
    await llenar(m);
    (await entregar(m)).flush(ENTREGADA);
    await asentar(m.f);
    await leer(m, YA_ENTREGADA);
    // Sigue el pendiente con su reintento; ya no se agregan nuevas ni se piden las guardadas.
    expect($(m, '[data-pendientes]')).not.toBeNull();
    expect($(m, '[data-fotos]')).toBeNull();
    m.ctl.expectNone(FOTOS);
    await pulsar(m, '[data-reintentar-foto]');
    const otra = m.ctl.expectOne({ url: `${API}/core/archivos`, method: 'POST' });
    expect(otra.request.headers.get('Idempotency-Key')).toBe(
      s.request.headers.get('Idempotency-Key'),
    );
    otra.flush(SUBIDA);
    await asentar(m.f);
    expect(m.f.componentInstance.fotosSinSubir()).toBe(0);
    m.ctl.expectOne(FOTOS).flush([SUBIDA]);
  });

  it('un archivo rechazado no queda pendiente ni oculta las fotografías guardadas', async () => {
    const m = await montar();
    const campo = $<HTMLInputElement>(m, '[data-fotos]')!;
    Object.defineProperty(campo, 'files', {
      value: [new File(['x'], 'nota.txt', { type: 'text/plain' })],
    });
    campo.dispatchEvent(new Event('change'));
    await asentar(m.f);
    expect($(m, '[data-foto="error"]')).not.toBeNull();
    expect($(m, '[data-pendientes]')).toBeNull();
    expect(m.f.componentInstance.fotosSinSubir()).toBe(0);
    await llenar(m);
    (await entregar(m)).flush(ENTREGADA);
    await asentar(m.f);
    await releerGuardada(m);
    expect($(m, '[data-fotos-guardadas]')).not.toBeNull();
  });

  it('sin servidor la fotografía queda pendiente y no sale', async () => {
    const m = await montar();
    const p = TestBed.inject(ConexionServicio).verificar();
    m.ctl.expectOne(`${API}/core/salud`).error(new ProgressEvent('error'));
    await p;
    await asentar(m.f);
    await fotografiar(m);
    m.ctl.expectNone(`${API}/core/archivos`);
    expect($(m, '[data-reintentar-todas]')!.disabled).toBe(true);
    expect($(m, '[data-entregar]')!.disabled).toBe(true);
  });

  it('sin la acción «entregar» no hay captura de fotografías', async () => {
    const m = await montar({ orden: { ...LISTA, acciones: [] } });
    expect($(m, '[data-fotos]')).toBeNull();
  });
});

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
    await releerGuardada(m);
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
    await asentar(m.f);
    await releerGuardada(m);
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
    await releerGuardada(m);
    expect($(m, '[data-entregada]')).not.toBeNull();
    expect($(m, '[data-entrego]')!.textContent).toContain('Asesor Ficticio');
    expect($(m, '[data-entregar]')).toBeNull();
    // El aviso de relectura y la versión que trae lo guardado.
    expect(m.versiones).toEqual([null, 21]);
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
