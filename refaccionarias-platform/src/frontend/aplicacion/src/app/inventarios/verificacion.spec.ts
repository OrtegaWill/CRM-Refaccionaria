import { TestBed } from '@angular/core/testing';
import { Router } from '@angular/router';
import { SesionServicio } from '@nucleo';
import { NotificacionServicio, SuperposicionServicio } from '@ui';
import { violacionesAxe } from '@ui/pruebas/axe';
import {
  API,
  asentar,
  boton,
  campoPorEtiqueta,
  capa,
  conSesion,
  configurar,
  escribir,
  limpiar,
  responderPermisos,
  respuestaDeInicio,
} from '../../pruebas/aplicacion';
import { INV } from '../../pruebas/inv';
import { permisos } from '../../pruebas/ter-cat';
import { Verificacion } from './verificacion';

const ULTIMA = `${INV}/verificaciones/ultima`;
const VERIFICAR = `${INV}/verificaciones`;
const RECALCULAR = `${INV}/verificaciones/recalcular`;
const TODOS = ['inv.existencia.consultar', 'inv.saldo.recalcular', 'inv.conteo.ejecutar'];

const cifras = (existencia: number, suma: number) => ({
  existencia,
  sumaDeMovimientos: suma,
  reservado: 0,
  sumaDeReservas: 0,
  enTransito: 0,
  sumaDeTransito: 0,
});
const DIF = {
  conceptoId: 'c-1',
  codigo: 'COD-001',
  nombre: 'Concepto de prueba uno',
  almacenId: 'al-1',
  almacenNombre: 'Almacén de prueba uno',
  detectado: cifras(12, 10),
  vigente: cifras(12, 10),
  persiste: true,
};
const YA = {
  ...DIF,
  conceptoId: 'c-2',
  codigo: 'COD-002',
  vigente: cifras(5, 5),
  detectado: cifras(7, 5),
  persiste: false,
};
const consulta = (datos: object[] = [DIF], diferencias = datos.length) => ({
  verificacion: {
    id: 'v-1',
    iniciadaEn: '2026-12-05T08:00:00-06:00',
    terminadaEn: '2026-12-05T08:00:05-06:00',
    saldosRevisados: 40,
    diferencias,
  },
  datos,
});
const NUNCA = { verificacion: null, datos: [] };
const RECALCULO = {
  lineas: [
    {
      conceptoId: 'c-1',
      codigo: 'COD-001',
      nombre: 'Concepto de prueba uno',
      almacenId: 'al-1',
      recalculado: true,
      antes: { existencia: 12, reservado: 0, enTransito: 0 },
      despues: { existencia: 10, reservado: 0, enTransito: 0 },
      disponibleNegativo: false,
    },
  ],
};

async function montar(respuesta: object = consulta(), p: string[] = TODOS) {
  const ctl = configurar();
  await conSesion(ctl, permisos(...p));
  const f = TestBed.createComponent(Verificacion);
  await asentar(f);
  if (p.includes('inv.existencia.consultar')) ctl.expectOne(ULTIMA).flush(respuesta);
  await asentar(f);
  return { f, ctl, el: f.nativeElement as HTMLElement };
}
type Montaje = Awaited<ReturnType<typeof montar>>;

/** Los controles nativos se activan con teclado; se comprueba que admiten foco antes de activarlos. */
async function pulsar(m: Montaje, e: HTMLElement | null) {
  expect(e).not.toBeNull();
  e!.focus();
  expect(document.activeElement).toBe(e);
  expect(e!.tabIndex).toBeGreaterThanOrEqual(0);
  e!.click();
  await asentar(m.f);
}

async function abrirDialogo(m: Montaje, motivo = 'Saldo alterado en prueba') {
  await pulsar(m, m.el.querySelector<HTMLElement>('[data-marca]'));
  await pulsar(m, boton(m.el, 'Recalcular marcadas (1)'));
  escribir(campoPorEtiqueta(capa(), 'Motivo'), motivo);
  await asentar(m.f);
}
const enviar = (m: Montaje) => pulsar(m, boton(capa(), 'Recalcular'));
/** Entra otra persona en la misma PC, con la pantalla todavía viva. */
async function entrarBeto(m: Montaje) {
  const p = TestBed.inject(SesionServicio).iniciar('beto', 'secreta-123');
  m.ctl.expectOne(`${API}/core/sesiones`).flush(respuestaDeInicio(2));
  await p;
  responderPermisos(m.ctl, permisos(...TODOS));
  await asentar(m.f);
}
const aviso = () => TestBed.inject(NotificacionServicio);
const espia = () => vi.spyOn(aviso(), 'mostrar');

describe('Verificación de saldos (IT-377; SPEC-INV-001 §5.1, FR-INV-005, CP-INV-89)', () => {
  afterEach(limpiar);

  it('CP-INV-89: nunca verificada se dice como tal; sin violaciones de accesibilidad', async () => {
    const m = await montar(NUNCA);
    expect(m.el.textContent).toContain('Nunca verificada');
    expect(m.el.querySelector('table')).toBeNull();
    expect(await violacionesAxe(m.el)).toEqual([]);
  });

  it('CP-INV-89: sin diferencias muestra fecha, saldos revisados y el estado vacío', async () => {
    const m = await montar(consulta([]));
    const t = m.el.querySelector('[data-resumen]')?.textContent?.replace(/\s+/g, ' ');
    expect(t).toContain('Saldos revisados: 40. Diferencias halladas: 0.');
    expect(m.el.textContent).toContain('Sin diferencias');
  });

  it('AC-INV-11: muestra guardado 12, según movimientos 10, lo que ya coincide no se marca, y avisa del recorte', async () => {
    const m = await montar(consulta([DIF, YA], 120));
    const t = m.el.textContent?.replace(/\s+/g, ' ') ?? '';
    expect(t).toContain('guardado 12, según movimientos 10');
    expect(t).toContain('Al verificar: guardado 7, según movimientos 5');
    expect(t).toContain('Ya coincide');
    expect(t).toContain('Se muestran 2 de 120 diferencias');
    expect(m.el.querySelectorAll('[data-marca]')).toHaveLength(1);
    expect(await violacionesAxe(m.el)).toEqual([]);
  });

  it('CP-INV-89: sin inv.saldo.recalcular se consulta pero no hay ninguna acción', async () => {
    const m = await montar(consulta(), ['inv.existencia.consultar']);
    expect(m.el.textContent).toContain('guardado 12');
    expect(boton(m.el, 'Verificar ahora')).toBeNull();
    expect(boton(m.el, 'Recalcular')).toBeNull();
    expect(m.el.querySelector('input')).toBeNull();
  });

  it('sin permiso de consulta no pide nada y lo dice', async () => {
    const m = await montar(consulta(), []);
    m.ctl.expectNone(ULTIMA);
    expect(m.el.textContent).toContain('No tiene permiso');
  });

  it('si la consulta falla se muestra el error y Reintentar vuelve a pedir', async () => {
    const ctl = configurar();
    await conSesion(ctl, permisos(...TODOS));
    const f = TestBed.createComponent(Verificacion);
    await asentar(f);
    ctl.expectOne(ULTIMA).flush({}, { status: 500, statusText: 'x' });
    await asentar(f);
    const el = f.nativeElement as HTMLElement;
    expect(el.querySelector('[data-error]')).not.toBeNull();
    expect(el.textContent).not.toContain('Nunca verificada');
    boton(el, 'Reintentar')?.click();
    await asentar(f);
    ctl.expectOne(ULTIMA).flush(NUNCA);
    await asentar(f);
    expect(el.textContent).toContain('Nunca verificada');
  });

  it('verificar ahora: POST sin cuerpo con clave; sin respuesta se repite con la misma clave', async () => {
    const m = await montar(NUNCA);
    await pulsar(m, boton(m.el, 'Verificar ahora'));
    const a = m.ctl.expectOne(VERIFICAR);
    expect(a.request.method).toBe('POST');
    expect(a.request.body).toBeNull();
    const k = a.request.headers.get('Idempotency-Key');
    expect(k).toBeTruthy();
    boton(m.el, 'Verificar ahora')?.click();
    m.ctl.expectNone(VERIFICAR);
    a.flush({}, { status: 503, statusText: 'x' });
    await asentar(m.f);
    expect(m.el.querySelector('[data-sin-respuesta]')).not.toBeNull();
    await pulsar(m, boton(m.el, 'Reintentar la verificación'));
    const b = m.ctl.expectOne(VERIFICAR);
    expect(b.request.headers.get('Idempotency-Key')).toBe(k);
    b.flush(consulta(), { status: 201, statusText: 'Created' });
    await asentar(m.f);
    expect(m.el.textContent).toContain('guardado 12');
  });

  it('AC-INV-11: marcar, motivo, antes y después, recalcular con cuerpo exacto, resultado con foco y relectura', async () => {
    const m = await montar();
    await pulsar(m, boton(m.el, 'Recalcular marcadas (0)'));
    expect(m.el.querySelector('[data-falta-marcar]')).not.toBeNull();
    await pulsar(m, m.el.querySelector<HTMLElement>('[data-todas]'));
    await pulsar(m, boton(m.el, 'Recalcular marcadas (1)'));
    const t = capa().textContent?.replace(/\s+/g, ' ') ?? '';
    expect(t).toContain('antes 12, después 10');
    await enviar(m);
    m.ctl.expectNone(RECALCULAR);
    expect(capa().textContent).toContain('Escriba el motivo.');
    escribir(campoPorEtiqueta(capa(), 'Motivo'), 'x'.repeat(201));
    await enviar(m);
    m.ctl.expectNone(RECALCULAR);
    escribir(campoPorEtiqueta(capa(), 'Motivo'), '  Saldo alterado en prueba ');
    expect(await violacionesAxe(capa())).toEqual([]);
    await enviar(m);
    const q = m.ctl.expectOne(RECALCULAR);
    expect(q.request.method).toBe('POST');
    expect(q.request.body).toEqual({
      lineas: [{ conceptoId: 'c-1', almacenId: 'al-1' }],
      motivo: 'Saldo alterado en prueba',
    });
    expect(q.request.headers.get('Idempotency-Key')).toBeTruthy();
    q.flush(RECALCULO);
    await asentar(m.f);
    m.ctl.expectOne(ULTIMA).flush(consulta([{ ...DIF, vigente: cifras(10, 10), persiste: false }]));
    await asentar(m.f);
    const r = m.el.querySelector<HTMLElement>('[data-resultado]');
    expect(r?.textContent).toContain('existencia antes 12, después 10');
    expect(document.activeElement).toBe(r);
    expect(boton(m.el, 'Recalcular marcadas')).toBeNull();
  });

  it('CP-INV-89: error de conteo en español, con enlace al conteo que estorba; no se cierra el diálogo', async () => {
    const m = await montar();
    await abrirDialogo(m);
    await enviar(m);
    m.ctl.expectOne(RECALCULAR).flush(
      {
        codigo: 'inv.verificacion.producto_en_conteo',
        conteoId: 'ct-9',
        folio: 'CNT-9',
        estado: 'cerrado',
      },
      { status: 422, statusText: 'x' },
    );
    await asentar(m.f);
    expect(capa().textContent).toContain('Cancele el conteo y después recalcule');
    expect(capa().textContent).toContain('Conteo CNT-9 (cerrado)');
    const ir = vi.spyOn(TestBed.inject(Router), 'navigate').mockResolvedValue(true);
    const enlace = capa().querySelector<HTMLAnchorElement>('a')!;
    expect(enlace.getAttribute('href')).toBe('/existencias/conteos/ct-9');
    enlace.click();
    await asentar(m.f);
    expect(ir).toHaveBeenCalledWith(['/existencias/conteos', 'ct-9']);
    m.ctl.expectOne(ULTIMA).flush(consulta());
  });

  it('sin permiso de conteos el error dice el folio sin enlace; origen inconsistente en español', async () => {
    const m = await montar(consulta(), ['inv.existencia.consultar', 'inv.saldo.recalcular']);
    await abrirDialogo(m);
    await enviar(m);
    m.ctl
      .expectOne(RECALCULAR)
      .flush(
        { codigo: 'inv.verificacion.producto_en_conteo', conteoId: 'ct-9', folio: 'CNT-9' },
        { status: 422, statusText: 'x' },
      );
    await asentar(m.f);
    expect(capa().textContent).toContain('CNT-9');
    expect(capa().querySelector('a')).toBeNull();
    await enviar(m);
    m.ctl
      .expectOne(RECALCULAR)
      .flush({ codigo: 'inv.verificacion.origen_inconsistente' }, { status: 422, statusText: 'x' });
    await asentar(m.f);
    expect(capa().textContent).toContain('revise las reservas y los traspasos');
  });

  it('respuesta perdida: queda congelado y se repite el mismo cuerpo con la misma clave', async () => {
    const m = await montar();
    await abrirDialogo(m);
    await enviar(m);
    const a = m.ctl.expectOne(RECALCULAR);
    a.error(new ProgressEvent('error'));
    await asentar(m.f);
    expect(capa().querySelector('[data-sin-respuesta]')).not.toBeNull();
    expect(campoPorEtiqueta(capa(), 'Motivo')?.disabled).toBe(true);
    await pulsar(m, boton(capa(), 'Reintentar el mismo envío'));
    const b = m.ctl.expectOne(RECALCULAR);
    expect(b.request.body).toEqual(a.request.body);
    expect(b.request.headers.get('Idempotency-Key')).toBe(a.request.headers.get('Idempotency-Key'));
    b.flush(RECALCULO);
    await asentar(m.f);
    m.ctl.expectOne(ULTIMA).flush(consulta([]));
  });

  it('cerrar en vuelo pide confirmación; la lista se relee al cerrar y con la respuesta tardía', async () => {
    const m = await montar();
    await abrirDialogo(m);
    await enviar(m);
    const q = m.ctl.expectOne(RECALCULAR);
    const mostrar = espia();
    await pulsar(m, boton(capa(), 'Cancelar'));
    expect(capa().textContent).toContain('pudo quedar aplicado');
    await pulsar(m, boton(capa(), 'Cerrar sin confirmar'));
    m.ctl.expectOne(ULTIMA).flush(consulta());
    q.flush(RECALCULO);
    await asentar(m.f);
    m.ctl.expectOne(ULTIMA).flush(consulta([]));
    expect(mostrar).toHaveBeenCalledWith('El recálculo que usted cerró sí quedó aplicado.');
  });

  it('cerrado en vuelo y terminada la sesión, la respuesta tardía no avisa a la sesión siguiente', async () => {
    const m = await montar();
    await abrirDialogo(m);
    await enviar(m);
    const q = m.ctl.expectOne(RECALCULAR);
    await pulsar(m, boton(capa(), 'Cancelar'));
    await pulsar(m, boton(capa(), 'Cerrar sin confirmar'));
    m.ctl.expectOne(ULTIMA).flush(consulta());
    TestBed.inject(SuperposicionServicio).cerrarTodo();
    TestBed.inject(SesionServicio).cerrarLocal('usuario');
    const mostrar = espia();
    if (!q.cancelled) q.flush(RECALCULO);
    await asentar(m.f);
    expect(mostrar).not.toHaveBeenCalled();
    m.ctl.match(() => true);
  });

  const finales = [
    ['termina la sesión', async () => TestBed.inject(SesionServicio).cerrarLocal('usuario')],
    ['entra otro usuario', entrarBeto],
  ] as const;
  const respuestas = [
    ['con éxito', 201, consulta()],
    ['sin respuesta útil', 503, {}],
  ] as const;

  for (const [caso, cambiar] of finales)
    for (const [como, status, cuerpo] of respuestas)
      it(`«Verificar ahora» en vuelo, ${caso} y responde ${como}: no se pinta nada ni queda reintento`, async () => {
        const m = await montar(NUNCA);
        await pulsar(m, boton(m.el, 'Verificar ahora'));
        const q = m.ctl.expectOne(VERIFICAR);
        const mostrar = espia();
        await cambiar(m);
        await asentar(m.f);
        expect(q.cancelled).toBe(false);
        q.flush(cuerpo, { status, statusText: 'x' });
        await asentar(m.f);
        // Con la sesión terminada, la persona siguiente vuelve a entrar en la misma pantalla.
        if (TestBed.inject(SesionServicio).usuario() !== 'beto') await entrarBeto(m);
        expect(m.el.querySelector('table')).toBeNull();
        expect(m.el.querySelector('[data-resumen]')).toBeNull();
        expect(m.el.querySelector('[data-sin-respuesta]')).toBeNull();
        expect(m.el.querySelector('[data-error-accion]')).toBeNull();
        expect(boton(m.el, 'Reintentar la verificación')).toBeNull();
        expect(mostrar).not.toHaveBeenCalled();
        m.ctl.expectNone(VERIFICAR);
      });

  it('al cambiar de sesión se limpian el error de lectura y el de la acción', async () => {
    const m = await montar(consulta([]));
    await pulsar(m, boton(m.el, 'Actualizar'));
    m.ctl.expectOne(ULTIMA).flush({}, { status: 500, statusText: 'x' });
    await asentar(m.f);
    await pulsar(m, boton(m.el, 'Verificar ahora'));
    m.ctl
      .expectOne(VERIFICAR)
      .flush({ codigo: 'core.datos_invalidos' }, { status: 422, statusText: 'x' });
    await asentar(m.f);
    expect(m.el.querySelector('[data-error]')).not.toBeNull();
    expect(m.el.querySelector('[data-error-accion]')).not.toBeNull();
    await entrarBeto(m);
    expect(m.el.querySelector('[data-error]')).toBeNull();
    expect(m.el.querySelector('[data-error-accion]')).toBeNull();
  });
});
