import { TestBed } from '@angular/core/testing';
import { CODIFICADOR_DE_FOTOS } from '@nucleo/taller';
import { violacionesAxe } from '@ui/pruebas/axe';
import { asentar, boton, conSesion, limpiar, escribir } from '../../pruebas/aplicacion';
import { ORDEN, RECEPCION, TAL, configurarTaller, pag, permisosTal } from './ayudas-de-prueba';
import { OrdenFicha } from './orden-ficha';

async function montar(
  orden: object = ORDEN,
  permisos = ['tal.orden.consultar', 'tal.orden.abrir'],
) {
  const codificador = {
    decodificar: async () => ({ ancho: 10, alto: 10 }),
    aJpeg: async () => new Blob([new Uint8Array([0xff, 0xd8, 0xff, 0xd9])], { type: 'image/jpeg' }),
  };
  const ctl = configurarTaller('o-1', [{ provide: CODIFICADOR_DE_FOTOS, useValue: codificador }]);
  await conSesion(ctl, permisosTal(...permisos));
  const f = TestBed.createComponent(OrdenFicha);
  f.detectChanges();
  ctl.expectOne(`${TAL}/ordenes/o-1`).flush(orden);
  await asentar(f);
  ctl.expectOne(`${TAL}/ordenes/o-1/recepcion`).flush(RECEPCION);
  await asentar(f);
  return { f, ctl, el: f.nativeElement as HTMLElement };
}
const pestana = (el: HTMLElement, texto: string) =>
  Array.from(el.querySelectorAll<HTMLElement>('[role="tab"]')).find((t) =>
    t.textContent?.includes(texto),
  )!;
const acciones = (el: HTMLElement) =>
  Array.from(el.querySelectorAll('[data-accion]')).map((b) => b.getAttribute('data-accion'));

describe('Ficha de la orden (IT-389; SPEC-TAL-001 §6.1, punto 8)', () => {
  afterEach(() => limpiar());

  it('los botones son exactamente los de `acciones`: dos respuestas distintas', async () => {
    const a = await montar({ ...ORDEN, acciones: ['editarRecepcion', 'aceptar', 'cancelar'] });
    expect(acciones(a.el)).toEqual(['editarRecepcion', 'aceptar', 'cancelar']);
    expect(a.el.textContent).toContain('Cancelar la orden');
    limpiar();
    TestBed.resetTestingModule();
    const b = await montar({ ...ORDEN, estado: 'enDiagnostico', acciones: ['crearPresupuesto'] });
    expect(acciones(b.el)).toEqual(['crearPresupuesto']);
    expect(b.el.textContent).toContain('En diagnóstico');
  });

  it('las acciones por línea no salen como «próxima entrega» en el encabezado (IT-605)', async () => {
    const m = await montar({
      ...ORDEN,
      estado: 'enProceso',
      acciones: [
        'asignar',
        'solicitarSurtido',
        'completarReservas',
        'entregarRefaccion',
        'devolverRefaccion',
        'ajustarRequerido',
        'sustituir',
        'cancelarLinea',
        'registrarActividad',
        'terminarTrabajo',
      ],
    });
    expect(acciones(m.el)).toEqual(['asignar', 'terminarTrabajo']);
    expect(m.el.querySelector('[data-accion][disabled]')).toBeNull();
  });

  it('muestra «Sin aceptación» en el encabezado y la recepción guardada', async () => {
    const m = await montar();
    expect(m.el.querySelector('[data-sin-aceptacion]')).not.toBeNull();
    expect(m.el.textContent).toContain('S-000001');
    expect(m.el.textContent).toContain('Golpe leve');
    expect(m.el.textContent).toContain('Gato');
    expect(await violacionesAxe(m.el)).toEqual([]);
  });

  it('IT-872: sin cierre, cobro complementario ni entrega no hay pestaña «Entrega» ni sección vacía', async () => {
    const m = await montar();
    expect(pestana(m.el, 'Entrega')).toBeUndefined();
    expect(m.el.textContent).not.toContain('llega en una próxima entrega');
    TestBed.resetTestingModule();
    const lista = await montar({ ...ORDEN, estado: 'listaEntrega', acciones: [] });
    expect(pestana(lista.el, 'Entrega')).toBeTruthy();
  });

  it('IT-872: «Sin aceptación» sale una sola vez en el encabezado y las alertas van con su texto', async () => {
    const m = await montar({
      ...ORDEN,
      sinAceptacion: true,
      alertas: ['sinAceptacion', 'complementarioPendiente'],
    });
    const encabezado = m.el.querySelector('header.encabezado')?.textContent ?? '';
    expect(encabezado.split('Sin aceptación').length - 1).toBe(1);
    expect(encabezado).not.toContain('Sin aceptacion');
    expect(encabezado).toContain('Trabajo adicional por autorizar');
  });

  it('la acción «cerrar» lleva a la pestaña «Entrega» con las condiciones (IT-568 B)', async () => {
    const m = await montar({ ...ORDEN, estado: 'enControlCalidad', acciones: ['cerrar'] });
    (m.el.querySelector('[data-accion="cerrar"]') as HTMLButtonElement).click();
    await asentar(m.f);
    m.ctl.expectOne(`${TAL}/ordenes/o-1/condiciones-cierre`);
    expect(pestana(m.el, 'Entrega').getAttribute('aria-selected')).toBe('true');
    expect(m.el.querySelector('app-taller-cierre')).not.toBeNull();
    expect(m.el.textContent).not.toContain('llega en una próxima entrega');
  });

  it('«cobroComplementario» lleva a «Entrega»; principal cancelado ofrece el nuevo cierre (IT-568 C)', async () => {
    const m = await montar(
      { ...ORDEN, estado: 'listaEntrega', acciones: ['cobroComplementario'] },
      ['tal.orden.consultar', 'tal.orden.cerrar', 'tal.importe.consultar'],
    );
    (m.el.querySelector('[data-accion="cobroComplementario"]') as HTMLButtonElement).click();
    await asentar(m.f);
    expect(pestana(m.el, 'Entrega').getAttribute('aria-selected')).toBe('true');
    expect(m.el.querySelector('app-taller-cierre')).toBeNull();
    m.ctl.expectOne(`${TAL}/ordenes/o-1/condiciones-cierre`).flush({
      cumple: true,
      condiciones: [],
      lineas: [
        {
          lineaId: 'l-1',
          tipo: 'refaccion',
          estado: 'realizada',
          autorizada: 2,
          consumida: 2,
          aCobrar: 1,
          noCobrada: 1,
        },
      ],
      version: ORDEN.version,
    });
    await asentar(m.f);
    m.ctl.expectOne(`${TAL}/ordenes/o-1/lineas`).flush({ elementos: [] });
    await asentar(m.f);
    escribir(m.el.querySelector('app-taller-complementario [data-cantidad]'), '1');
    await asentar(m.f);
    (m.el.querySelector('[data-calcular]') as HTMLButtonElement).click();
    await asentar(m.f);
    m.ctl
      .expectOne(`${TAL}/ordenes/o-1/cobro-complementario`)
      .flush(
        { codigo: 'tal.cobro_complementario.principal_cancelado' },
        { status: 422, statusText: 'Regla' },
      );
    await asentar(m.f);
    (m.el.querySelector('[data-volver-a-cerrar]') as HTMLButtonElement).click();
    await asentar(m.f);
    expect(m.el.querySelector('app-taller-cierre')).not.toBeNull();
    m.ctl.expectOne(`${TAL}/ordenes/o-1/condiciones-cierre`);
  });

  it('«entregar» abre la entrega, también en teléfono; principal cancelado lleva a «Volver a cerrar» (IT-569)', async () => {
    const m = await montar(
      { ...ORDEN, estado: 'listaEntrega', acciones: ['pasarACredito', 'entregar'] },
      ['tal.orden.consultar', 'tal.orden.entregar', 'tal.orden.cerrar'],
    );
    for (const a of ['pasarACredito', 'entregar'])
      expect(m.el.querySelector(`[data-accion="${a}"]`)!.classList).toContain('tambien-telefono');
    (m.el.querySelector('[data-accion="entregar"]') as HTMLButtonElement).click();
    await asentar(m.f);
    expect(pestana(m.el, 'Entrega').getAttribute('aria-selected')).toBe('true');
    m.ctl.expectOne(`${TAL}/ordenes/o-1/entrega`).flush({
      estado: 'listaEntrega',
      condicionPago: 'documentoCancelado',
      documentos: [],
      lecturaIngreso: null,
      manoObra: { dias: null, uso: null },
      refaccion: { dias: null, uso: null },
      lineasConGarantia: [],
      version: ORDEN.version,
    });
    await asentar(m.f);
    m.ctl.expectOne(`${TAL}/ordenes/o-1/lineas`).flush({ elementos: [] });
    await asentar(m.f);
    expect(m.el.querySelector('app-taller-cierre')).not.toBeNull();
    expect(m.el.querySelector('[data-volver-a-cerrar-titulo]')).not.toBeNull();
    m.ctl.expectOne(`${TAL}/ordenes/o-1/condiciones-cierre`);
  });

  it('salir con una fotografía de entrega sin subir pide confirmación (IT-574)', async () => {
    const m = await montar({ ...ORDEN, estado: 'listaEntrega', acciones: ['entregar'] }, [
      'tal.orden.consultar',
      'tal.orden.entregar',
    ]);
    (m.el.querySelector('[data-accion="entregar"]') as HTMLButtonElement).click();
    await asentar(m.f);
    m.ctl.expectOne(`${TAL}/ordenes/o-1/entrega`).flush({
      estado: 'listaEntrega',
      condicionPago: 'pagado',
      documentos: [],
      lecturaIngreso: null,
      manoObra: { dias: null, uso: null },
      refaccion: { dias: null, uso: null },
      lineasConGarantia: [],
      version: ORDEN.version,
      entrega: null,
    });
    await asentar(m.f);
    m.ctl.expectOne(`${TAL}/ordenes/o-1/lineas`).flush({ elementos: [] });
    await asentar(m.f);
    const campo = m.el.querySelector('app-taller-entrega [data-fotos]') as HTMLInputElement;
    Object.defineProperty(campo, 'files', {
      value: [new File([new Uint8Array(5)], 'unidad.png', { type: 'image/png' })],
    });
    campo.dispatchEvent(new Event('change'));
    await asentar(m.f);
    m.ctl
      .expectOne({ url: '/api/v1/core/archivos', method: 'POST' })
      .error(new ProgressEvent('error'), { status: 0 });
    await asentar(m.f);
    const salida = (m.f.componentInstance as OrdenFicha).puedeSalir();
    await asentar(m.f);
    expect(document.body.textContent).toContain('Hay fotografías sin subir');
    boton(document.body, 'Salir')!.click();
    expect(await salida).toBe(true);
  });

  it('sin permiso de importes no hay pestaña de presupuesto; con él, sí (IT-534)', async () => {
    const sin = await montar();
    expect(pestana(sin.el, 'Presupuesto')).toBeUndefined();
    limpiar();
    TestBed.resetTestingModule();
    const con = await montar(ORDEN, ['tal.orden.consultar', 'tal.importe.consultar']);
    expect(pestana(con.el, 'Presupuesto')).toBeDefined();
  });

  it('«registrarCalidad» abre el control de calidad y el botón también sale en teléfono (IT-568)', async () => {
    const m = await montar({
      ...ORDEN,
      estado: 'enControlCalidad',
      acciones: ['registrarCalidad'],
    });
    const b = m.el.querySelector<HTMLButtonElement>('[data-accion="registrarCalidad"]')!;
    expect(b.disabled).toBe(false);
    expect(b.classList).toContain('tambien-telefono');
    b.click();
    await asentar(m.f);
    expect(m.el.querySelector('app-taller-calidad')).not.toBeNull();
  });

  it('trabajo adicional por autorizar: aviso fijo (IT-534)', async () => {
    const m = await montar({ ...ORDEN, complementarioPendiente: true });
    expect(m.el.querySelector('[data-complementario]')!.textContent).toContain(
      'Trabajo adicional por autorizar',
    );
  });

  it('el diagnóstico se conserva al cambiar de pestaña y no pregunta al salir sin pendientes', async () => {
    const m = await montar();
    pestana(m.el, 'Diagnóstico').click();
    await asentar(m.f);
    m.ctl.expectOne(`${TAL}/ordenes/o-1/hallazgos`).flush({ elementos: [] });
    await asentar(m.f);
    pestana(m.el, 'Recepción').click();
    await asentar(m.f);
    pestana(m.el, 'Diagnóstico').click();
    await asentar(m.f);
    m.ctl.expectNone(`${TAL}/ordenes/o-1/hallazgos`);
    expect(await (m.f.componentInstance as OrdenFicha).puedeSalir()).toBe(true);
  });

  it('bitácora paginada en el orden que manda el servidor (ascendente por número)', async () => {
    const m = await montar();
    pestana(m.el, 'Bitácora').click();
    await asentar(m.f);
    const r = m.ctl.expectOne(`${TAL}/ordenes/o-1/bitacora?pagina=1&tamano=25`);
    r.flush(
      pag([
        {
          numero: 1,
          momento: '2026-12-06T10:00:00Z',
          accion: 'abrir',
          estadoAnterior: null,
          estadoNuevo: 'recibida',
          usuario: 'Ana',
          nota: null,
        },
        {
          numero: 2,
          momento: '2026-12-06T10:05:00Z',
          accion: 'aceptar',
          estadoAnterior: null,
          estadoNuevo: null,
          usuario: 'Ana',
          nota: 'Sin firma',
        },
      ]),
    );
    await asentar(m.f);
    const t = Array.from(m.el.querySelectorAll('[data-bitacora] li')).map(
      (l) => l.textContent ?? '',
    );
    expect(t[0]).toContain('1.');
    expect(t[1]).toContain('2.');
    expect(t[1]).toContain('Sin firma');
  });

  it('error de lectura: mensaje y «Reintentar»; con 404 dice que no existe', async () => {
    const ctl = configurarTaller();
    await conSesion(ctl, permisosTal('tal.orden.consultar'));
    const f = TestBed.createComponent(OrdenFicha);
    f.detectChanges();
    ctl
      .expectOne(`${TAL}/ordenes/o-1`)
      .flush({ codigo: 'core.no_existe' }, { status: 404, statusText: 'x' });
    await asentar(f);
    const el = f.nativeElement as HTMLElement;
    expect(el.querySelector('[data-error]')).not.toBeNull();
    expect(boton(el, 'Reintentar')).not.toBeNull();
  });

  it('«Registrar la aceptación» abre la aceptación dentro de la pestaña de recepción', async () => {
    const m = await montar();
    boton(m.el, 'Registrar la aceptación')!.click();
    await asentar(m.f);
    m.ctl.expectOne(`${TAL}/ordenes/o-1/recepcion`).flush(RECEPCION);
    await asentar(m.f);
    expect(m.el.querySelector('app-taller-aceptacion')).not.toBeNull();
  });
});
