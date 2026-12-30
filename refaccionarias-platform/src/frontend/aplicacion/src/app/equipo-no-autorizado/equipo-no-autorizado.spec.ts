import { TestBed } from '@angular/core/testing';
import { EquipoServicio } from '@nucleo/dispositivo/equipo.servicio';
import * as mensajes from '@nucleo/dispositivo/syn.mensajes';
import { violacionesAxe } from '@ui/pruebas/axe';
import { API, asentar, boton, configurar } from '../../pruebas/aplicacion';
import { EquipoNoAutorizado } from './equipo-no-autorizado';

function montar(motivo: 'suspendida' | 'revocada' | 'no-reconocida' | null, compacto = false) {
  const ctl = configurar([], { banderas: { pcConParDeClaves: true } });
  const f = TestBed.createComponent(EquipoNoAutorizado);
  f.componentRef.setInput('motivo', motivo);
  f.componentRef.setInput('compacto', compacto);
  return { f, ctl, el: f.nativeElement as HTMLElement };
}

describe('Equipo no autorizado (IT-850)', () => {
  it('criterio 11: los ocho textos de la propuesta, literales', () => {
    expect(mensajes.MENSAJE_EQUIPO_PC_SIN_IDENTIDAD).toBe(
      'Esta computadora no está autorizada. Si abriste otra cuenta de Windows, vuelve a la de siempre. Si no, pide un código al administrador y ejecuta «Autorizar equipo».',
    );
    expect(mensajes.MENSAJE_EQUIPO_TELEFONO_SIN_IDENTIDAD).toBe(
      'Este dispositivo no está autorizado. Pide un código al administrador y escríbelo aquí.',
    );
    expect(mensajes.MENSAJE_EQUIPO_IPHONE_OTRO_NAVEGADOR).toBe(
      'En este iPhone el sistema se abre con Safari.',
    );
    expect(mensajes.MENSAJE_EQUIPO_SUSPENDIDO).toBe(
      'Este equipo está suspendido. Pide al administrador que lo reactive. No necesitas un código.',
    );
    expect(mensajes.MENSAJE_EQUIPO_REVOCADO).toBe(
      'Se retiró la autorización de este equipo. Para usarlo otra vez, pide un código nuevo.',
    );
    expect(mensajes.MENSAJE_EQUIPO_NO_RECONOCIDO).toBe(
      'El certificado de este equipo no está registrado en esta sucursal. Pide ayuda al administrador.',
    );
    expect(mensajes.MENSAJE_EQUIPO_CODIGO_NO_VALIDO).toBe(
      'El código no es válido o ya venció. Pide uno nuevo.',
    );
    expect(mensajes.MENSAJE_EQUIPO_DEMASIADOS_INTENTOS).toBe(
      'Hubo demasiados intentos. Espera 15 minutos y vuelve a probar.',
    );
  });

  it('MENSAJES_SYN no cambia: syn.activacion.no_valida conserva su texto', () => {
    expect(mensajes.MENSAJES_SYN['syn.activacion.no_valida']).toBe(
      'El código no es válido: puede estar mal escrito, vencido, usado o con demasiados intentos.',
    );
  });

  const tonos = [
    ['suspendida', 'advertencia', mensajes.MENSAJE_EQUIPO_SUSPENDIDO],
    ['revocada', 'peligro', mensajes.MENSAJE_EQUIPO_REVOCADO],
    ['no-reconocida', 'peligro', mensajes.MENSAJE_EQUIPO_NO_RECONOCIDO],
  ] as const;
  for (const [motivo, tono, texto] of tonos) {
    it(`${motivo}: aviso de ${tono} con su texto, sin campo de código ni de contraseña`, async () => {
      const { f, el } = montar(motivo);
      await asentar(f);
      const aviso = el.querySelector('ui-aviso');
      expect(aviso?.getAttribute('data-tono')).toBe(tono);
      expect(aviso?.textContent?.trim()).toBe(texto);
      expect(el.querySelector('input')).toBeNull();
    });
  }

  it('teclado: el foco entra al título y «Volver a comprobar» repite la consulta', async () => {
    const { f, el, ctl } = montar('suspendida');
    await asentar(f);
    expect(document.activeElement?.id).toBe('titulo-equipo');
    const b = boton(el, 'Volver a comprobar');
    expect(b?.type).toBe('button');
    b?.click();
    ctl.expectOne(`${API}/syn/equipo`).flush({ autorizado: false, motivo: 'suspendida' });
    expect(TestBed.inject(EquipoServicio).estado()).toBe('consultando');
  });

  it('modo compacto: solo el aviso de «PC sin identidad», sin título ni botón', async () => {
    const { f, el } = montar(null, true);
    await asentar(f);
    expect(el.querySelector('[data-pc-sin-identidad]')?.textContent?.trim()).toBe(
      mensajes.MENSAJE_EQUIPO_PC_SIN_IDENTIDAD,
    );
    expect(el.querySelector('h1')).toBeNull();
    expect(el.querySelector('button')).toBeNull();
  });

  for (const [motivo] of tonos) {
    it(`axe sin hallazgos con ${motivo}`, async () => {
      const { f, el } = montar(motivo);
      await asentar(f);
      expect(await violacionesAxe(el)).toEqual([]);
    });
  }
});
