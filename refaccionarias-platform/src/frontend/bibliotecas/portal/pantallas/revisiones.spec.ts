import { provideHttpClient, withInterceptors } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { Router, provideRouter } from '@angular/router';
import { RouterTestingHarness } from '@angular/router/testing';
import { violacionesAxe } from '@ui/pruebas/axe';
import { interceptorDelPortal } from '../portal.interceptor';
import { rutasDelPortal } from '../portal.rutas';
import { SesionDelPortal } from '../sesion-del-portal';

const P = '/api/v1/portal';
const LISTA = `${P}/revisiones`;

const revision = (id: string, mas: object = {}) => ({
  id,
  sucursalId: 's-1',
  operacionId: 'op-' + id,
  primeraSecuencia: 1,
  ultimaSecuencia: 1,
  estado: 'enRevision',
  motivo: 'error',
  referenciaTipo: null,
  referenciaId: null,
  detalle: 'Detalle ficticio',
  intentos: 2,
  detenidaEn: '2026-12-14T16:00:00Z',
  resolucion: null,
  resueltoPor: null,
  resueltoEn: null,
  nota: null,
  version: 1,
  ...mas,
});

async function montar(nivel: 'contrasena' | 'completa' = 'completa') {
  TestBed.configureTestingModule({
    providers: [
      provideHttpClient(withInterceptors([interceptorDelPortal])),
      provideHttpClientTesting(),
      provideRouter([{ path: 'portal', children: rutasDelPortal }]),
    ],
  });
  const sesion = TestBed.inject(SesionDelPortal);
  sesion.entro('marca-uno');
  if (nivel === 'completa') sesion.completo('marca-dos');
  const harness = await RouterTestingHarness.create('/portal/revisiones');
  const ctl = TestBed.inject(HttpTestingController);
  const raiz = (): HTMLElement => harness.fixture.nativeElement;
  const listo = async () => {
    for (let i = 0; i < 4; i++) {
      await new Promise((r) => setTimeout(r));
      harness.fixture.detectChanges();
    }
    await harness.fixture.whenStable();
  };
  await listo();
  const boton = (texto: string) =>
    Array.from(raiz().querySelectorAll('button')).find((b) => b.textContent?.trim() === texto)!;
  const pulsar = async (texto: string) => {
    boton(texto).click();
    await listo();
  };
  const escribir = async (nota: string) => {
    const campo = raiz().querySelector<HTMLInputElement>('[data-resolver] input')!;
    campo.value = nota;
    campo.dispatchEvent(new Event('input'));
    await listo();
  };
  const elegir = async (id: string, valor: string) => {
    const s = raiz().querySelector<HTMLSelectElement>(`#${id}`)!;
    s.value = valor;
    s.dispatchEvent(new Event('change'));
    await listo();
  };
  const lista = () => ctl.expectOne((p) => p.url === LISTA);
  const aviso = () => raiz().querySelector('[data-aviso]')?.textContent?.trim() ?? null;
  const foco = () => raiz().ownerDocument.activeElement;
  return { ctl, raiz, listo, boton, pulsar, escribir, elegir, lista, aviso, foco };
}

async function abrir(elementos: object[] = [revision('r-1')]) {
  const m = await montar();
  m.ctl
    .expectOne(`${P}/sucursales/estado`)
    .flush({ elementos: [{ sucursalId: 's-1', nombre: 'Norte Ficticia' }] });
  m.lista().flush({ elementos });
  await m.listo();
  return m;
}

describe('Portal: cola de revisión (IT-665; SPEC-SYN-003 §6; SPEC-SYN-002 §8.4; FR-SYN-009)', () => {
  it('lista con nombre, motivo, detalle, intentos, fecha y estado; las cerradas sin acciones; menú; axe', async () => {
    const m = await abrir([
      revision('r-1'),
      revision('r-2', {
        sucursalId: 's-9',
        estado: 'cerrada',
        motivo: 'falta',
        resolucion: 'aplicada',
      }),
    ]);
    const [abierta, cerrada] = Array.from(m.raiz().querySelectorAll('[data-revision]'));
    expect(abierta!.querySelector('h2')!.textContent).toContain('Norte Ficticia');
    for (const texto of ['Error al aplicar', 'Detalle ficticio', '14/12/26', 'En revisión', '2'])
      expect(abierta!.textContent).toContain(texto);
    expect(cerrada!.querySelector('h2')!.textContent!.trim()).toBe('s-9');
    expect(cerrada!.textContent).toContain('Cerrada');
    expect(cerrada!.querySelector('button')).toBeNull();
    expect(m.raiz().querySelector('a[href="/portal/revisiones"]')).not.toBeNull();
    expect(await violacionesAxe(m.raiz())).toEqual([]);
    await m.pulsar('Descartar');
    expect(await violacionesAxe(m.raiz())).toEqual([]);
    m.ctl.verify();
  });

  it('mutación 1: sin nota o con más de 500 caracteres no se envía; con 500 sí, recortada', async () => {
    const m = await abrir();
    for (const boton of ['Reintentar', 'Descartar']) {
      await m.pulsar(boton);
      const confirmar =
        boton === 'Reintentar' ? 'Confirmar reintento' : ('Confirmar descarte' as const);
      await m.escribir('   ');
      await m.pulsar(confirmar);
      expect(m.raiz().textContent).toContain('Escribe una nota que explique la decisión.');
      await m.escribir('a'.repeat(501));
      await m.pulsar(confirmar);
      expect(m.raiz().textContent).toContain('La nota admite 500 caracteres como máximo.');
      m.ctl.expectNone((p) => p.method === 'POST');
      await m.pulsar('Cancelar');
      expect(m.foco()).toBe(m.boton(boton));
    }
    await m.pulsar('Reintentar');
    await m.escribir(`  ${'a'.repeat(500)}  `);
    await m.pulsar('Confirmar reintento');
    expect(m.ctl.expectOne(`${LISTA}/r-1/reintentar`).request.body).toEqual({
      nota: 'a'.repeat(500),
    });
  });

  it('mutación 2: reintentar va a su ruta; un envío a la vez; al cerrarse se avisa y se relee', async () => {
    const m = await abrir();
    await m.pulsar('Reintentar');
    expect(m.foco()).toBe(m.raiz().querySelector('[data-resolver] input'));
    await m.escribir('Ya llegó el dato');
    await m.pulsar('Confirmar reintento');
    await m.pulsar('Enviando…');
    await m.pulsar('Cancelar');
    const p = m.ctl.expectOne(`${LISTA}/r-1/reintentar`);
    expect(p.request.body).toEqual({ nota: 'Ya llegó el dato' });
    m.ctl.expectNone(`${LISTA}/r-1/resolver`);
    p.flush(revision('r-1', { estado: 'cerrada' }));
    await m.listo();
    m.lista().flush({ elementos: [revision('r-1', { estado: 'cerrada' })] });
    await m.listo();
    expect(m.aviso()).toContain('La operación se aplicó.');
    expect(m.foco()).toBe(m.boton('Actualizar'));
    m.ctl.verify();
  });

  it('mutación 2: descartar va a `/resolver` con `descartar`', async () => {
    const m = await abrir();
    await m.pulsar('Descartar');
    await m.escribir('Aviso repetido');
    await m.pulsar('Confirmar descarte');
    m.ctl.expectNone(`${LISTA}/r-1/reintentar`);
    const p = m.ctl.expectOne(`${LISTA}/r-1/resolver`);
    expect(p.request.body).toEqual({ resolucion: 'descartar', nota: 'Aviso repetido' });
    p.flush(revision('r-1', { estado: 'cerrada' }));
    await m.listo();
    m.lista().flush({ elementos: [] });
    await m.listo();
    expect(m.aviso()).toContain('La operación se descartó.');
  });

  it('mutación 3: el rechazo se dice con el mensaje del servidor, conserva la nota y relee', async () => {
    const m = await abrir();
    await m.pulsar('Descartar');
    await m.escribir('Intento de descarte');
    await m.pulsar('Confirmar descarte');
    m.ctl
      .expectOne(`${LISTA}/r-1/resolver`)
      .flush(
        { codigo: 'syn.revision.no_descartable', mensaje: 'Nunca dinero ni inventario.' },
        { status: 422, statusText: 'x' },
      );
    await m.listo();
    m.lista().flush({ elementos: [revision('r-1')] });
    await m.listo();
    expect(m.aviso()).toContain('Nunca dinero ni inventario.');
    expect(m.raiz().textContent).not.toContain('se descartó');
    expect(m.raiz().querySelector<HTMLInputElement>('[data-resolver] input')!.value).toBe(
      'Intento de descarte',
    );
  });

  it('mutación 3: un reintento que responde bien pero sigue abierto no se presenta como éxito', async () => {
    const m = await abrir();
    await m.pulsar('Reintentar');
    await m.escribir('Otro intento');
    await m.pulsar('Confirmar reintento');
    m.ctl
      .expectOne(`${LISTA}/r-1/reintentar`)
      .flush(revision('r-1', { motivo: 'detras', intentos: 3 }));
    await m.listo();
    m.lista().flush({ elementos: [revision('r-1', { motivo: 'detras', intentos: 3 })] });
    await m.listo();
    expect(m.aviso()).toContain('sigue detenida: Detrás de otra operación detenida');
    expect(m.raiz().textContent).not.toContain('se aplicó');
  });

  it('sin permiso se dice, al leer y al resolver; una respuesta perdida no se da por hecha', async () => {
    const m = await abrir();
    await m.pulsar('Reintentar');
    await m.escribir('Nota');
    await m.pulsar('Confirmar reintento');
    m.ctl
      .expectOne(`${LISTA}/r-1/reintentar`)
      .flush({ codigo: 'core.permiso.denegado', mensaje: 'x' }, { status: 403, statusText: 'x' });
    await m.listo();
    m.lista().flush({ elementos: [revision('r-1')] });
    await m.listo();
    expect(m.aviso()).toContain('No tienes permiso para esta acción.');

    await m.pulsar('Confirmar reintento');
    m.ctl.expectOne(`${LISTA}/r-1/reintentar`).error(new ProgressEvent('error'));
    await m.listo();
    m.lista().flush(
      { codigo: 'core.permiso.denegado', mensaje: 'x' },
      { status: 403, statusText: 'x' },
    );
    await m.listo();
    expect(m.aviso()).toContain('No se confirmó si se hizo.');
    expect(m.raiz().textContent).toContain('No tienes permiso para ver esta lista.');
    expect(m.raiz().textContent).not.toContain('No hay operaciones');
  });

  it('mutación 5: los filtros llegan a la petición y manda la última respuesta', async () => {
    const m = await abrir();
    await m.elegir('portal-filtro-sucursal', 's-1');
    const uno = m.lista();
    expect(uno.request.params.get('sucursalId')).toBe('s-1');
    expect(uno.request.params.has('motivo')).toBe(false);
    await m.elegir('portal-filtro-motivo', 'falta');
    const dos = m.lista();
    expect(dos.request.params.get('sucursalId')).toBe('s-1');
    expect(dos.request.params.get('motivo')).toBe('falta');
    dos.flush({ elementos: [] });
    await m.listo();
    uno.flush({ elementos: [revision('r-1')] });
    await m.listo();
    expect(m.raiz().textContent).toContain('No hay operaciones en la cola');
    m.ctl.verify();
  });

  it('D2: sin permiso de estado se muestra y se filtra por el identificador', async () => {
    const m = await montar();
    m.ctl
      .expectOne(`${P}/sucursales/estado`)
      .flush({ codigo: 'core.permiso.denegado' }, { status: 403, statusText: 'x' });
    m.lista().flush({ elementos: [revision('r-1')] });
    await m.listo();
    expect(m.raiz().querySelector('[data-revision] h2')!.textContent!.trim()).toBe('s-1');
    expect(m.raiz().querySelector('#portal-filtro-sucursal option[value="s-1"]')).not.toBeNull();
  });

  it('mutación 4: con solo la contraseña no abre ni pide nada', async () => {
    const m = await montar('contrasena');
    expect(TestBed.inject(Router).url).toBe('/portal/segundo-factor');
    m.ctl.expectNone((p) => p.url === LISTA);
    expect(m.raiz().querySelector('app-portal-revisiones')).toBeNull();
  });
});
