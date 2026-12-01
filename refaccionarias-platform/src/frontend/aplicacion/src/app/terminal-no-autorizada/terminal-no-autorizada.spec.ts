import { HttpClient } from '@angular/common/http';
import { TestBed } from '@angular/core/testing';
import { CapturaServicio, DispositivoServicio, SesionServicio } from '@nucleo';
import { violacionesAxe } from '@ui/pruebas/axe';
import {
  API,
  asentar,
  boton,
  configurar,
  configurarConPc,
  conSesion,
  conSesionConPc,
  identidadDePrueba,
  limpiar,
} from '../../pruebas/aplicacion';
import { TerminalNoAutorizada } from './terminal-no-autorizada';

type Motivo = 'suspendida' | 'revocada' | 'no-reconocida';

/** Sesión abierta desde una PC activada que luego recibe un 403 de PC no autorizada con ese motivo. */
async function conRechazo(motivo: Motivo | null, conPc = true) {
  let ctl;
  let almacen = null;
  if (conPc) {
    ({ ctl, almacen } = await configurarConPc(await identidadDePrueba()));
    await conSesionConPc(ctl, []);
  } else {
    ctl = configurar();
    await conSesion(ctl, []);
  }
  TestBed.inject(HttpClient)
    .get(`${API}/core/avisos`)
    .subscribe({ error: () => undefined });
  ctl
    .expectOne(`${API}/core/avisos`)
    .flush(
      { codigo: 'core.sesion.dispositivo_no_autorizado', ...(motivo ? { motivo } : {}) },
      { status: 403, statusText: 'Forbidden' },
    );
  const f = TestBed.createComponent(TerminalNoAutorizada);
  await asentar(f);
  return { f, ctl, almacen, el: f.nativeElement as HTMLElement };
}

describe('Terminal no autorizada: «Activar de nuevo» (IT-017, alcance 3; DEC-090)', () => {
  afterEach(() => {
    limpiar();
    vi.unstubAllGlobals();
  });

  it('SPEC-SYN-001 §5: con motivo revocada ofrece «Activar de nuevo»', async () => {
    const { el } = await conRechazo('revocada');
    expect(boton(el, 'Activar de nuevo')).not.toBeNull();
    expect(el.querySelector('[data-ayuda-revocada]')).not.toBeNull();
  });

  it('SPEC-SYN-001 §5: con motivo no-reconocida también lo ofrece', async () => {
    const { el } = await conRechazo('no-reconocida');
    expect(boton(el, 'Activar de nuevo')).not.toBeNull();
  });

  it('SPEC-SYN-001 §5: con motivo suspendida NO lo ofrece y explica que el administrador debe reactivarla', async () => {
    const { el } = await conRechazo('suspendida');
    expect(boton(el, 'Activar de nuevo')).toBeNull();
    expect(el.querySelector('[data-ayuda-suspendida]')?.textContent).toContain('reactive');
    expect(boton(el, 'Cerrar sesión')).not.toBeNull();
  });

  it('sin motivo en el 403 no lo ofrece (no se borra una identidad por una suposición)', async () => {
    const { el } = await conRechazo(null);
    expect(boton(el, 'Activar de nuevo')).toBeNull();
  });

  it('criterio 9: con la bandera apagada no hay «Activar de nuevo» ni texto de PC', async () => {
    const { el } = await conRechazo('revocada', false);
    expect(boton(el, 'Activar de nuevo')).toBeNull();
    expect(el.querySelector('[data-ayuda-revocada], [data-ayuda-suspendida]')).toBeNull();
  });

  describe('criterio 7: borra la identidad solo después de confirmar', () => {
    it('pedirlo solo abre la confirmación: la identidad sigue y la sesión conserva la pantalla', async () => {
      const { f, el, almacen } = await conRechazo('revocada');
      boton(el, 'Activar de nuevo')?.click();
      await asentar(f);
      expect(el.querySelector('[data-confirmar-activar]')).not.toBeNull();
      expect(el.querySelector('[role="alertdialog"]')).not.toBeNull();
      expect(almacen?.valor).not.toBeNull();
      expect(TestBed.inject(SesionServicio).estado()).toBe('terminal-no-autorizada');
    });

    it('el foco cae en «Seguir aquí», no en lo destructivo', async () => {
      const { f, el } = await conRechazo('revocada');
      boton(el, 'Activar de nuevo')?.click();
      await asentar(f);
      expect(document.activeElement).toBe(el.querySelector('[data-seguir]'));
    });

    it('«Seguir aquí» cancela: nada se borra y vuelve la pantalla anterior', async () => {
      const { f, el, almacen } = await conRechazo('revocada');
      boton(el, 'Activar de nuevo')?.click();
      await asentar(f);
      boton(el, 'Seguir aquí')?.click();
      await asentar(f);
      expect(almacen?.valor).not.toBeNull();
      expect(TestBed.inject(DispositivoServicio).dispositivoId()).toBe('pc-propia');
      expect(el.querySelector('[data-confirmar-activar]')).toBeNull();
      expect(boton(el, 'Activar de nuevo')).not.toBeNull();
    });

    it('confirmar borra la identidad, cierra la sesión local y pide activar', async () => {
      const { f, el, almacen } = await conRechazo('revocada');
      boton(el, 'Activar de nuevo')?.click();
      await asentar(f);
      boton(el, 'Borrar y activar de nuevo')?.click();
      await asentar(f);
      expect(almacen?.valor).toBeNull();
      expect(TestBed.inject(DispositivoServicio).requiereActivacion()).toBe(true);
      expect(TestBed.inject(SesionServicio).estado()).toBe('sin-sesion');
    });

    it('con captura lo dice: lo capturado sin guardar se perderá; sin captura, no', async () => {
      const a = await conRechazo('revocada');
      TestBed.inject(CapturaServicio).registrar(() => true);
      boton(a.el, 'Activar de nuevo')?.click();
      await asentar(a.f);
      expect(a.el.querySelector('[data-confirmar-activar]')?.textContent).toContain('se perderá');
      limpiar();
      TestBed.resetTestingModule();
      const b = await conRechazo('revocada');
      boton(b.el, 'Activar de nuevo')?.click();
      await asentar(b.f);
      expect(b.el.querySelector('[data-confirmar-activar]')?.textContent).toContain(
        'No hay nada capturado',
      );
    });

    it('si no se pudo borrar, lo dice y la sesión sigue en la pantalla', async () => {
      const { f, el, almacen } = await conRechazo('revocada');
      almacen!.borrar = async () => {
        throw new Error('no se pudo');
      };
      boton(el, 'Activar de nuevo')?.click();
      await asentar(f);
      boton(el, 'Borrar y activar de nuevo')?.click();
      await asentar(f);
      expect(el.querySelector('[data-error]')).not.toBeNull();
      expect(TestBed.inject(SesionServicio).estado()).toBe('terminal-no-autorizada');
    });
  });

  it('axe: la pantalla con «Activar de nuevo», su confirmación y la de suspendida, sin violaciones', async () => {
    const a = await conRechazo('revocada');
    expect(await violacionesAxe(a.el)).toEqual([]);
    boton(a.el, 'Activar de nuevo')?.click();
    await asentar(a.f);
    expect(await violacionesAxe(a.el)).toEqual([]);
    limpiar();
    TestBed.resetTestingModule();
    const b = await conRechazo('suspendida');
    expect(await violacionesAxe(b.el)).toEqual([]);
  });
});
