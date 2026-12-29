#version 330 core
in vec3 P,N,C,Q;
in vec2 U;
out vec4 dst;
uniform mat4 uState,uMood,uLimb;
uniform int uMaterial;
uniform float uArg;
const float TAU=6.283185307;
const vec3 V=vec3(0.,-.40274,.91531);
const vec3 L=vec3(.655,-.733,.185);
const vec3 peach=vec3(1.,.782,.691);
float sq(float v){return v*v;}
float sat(float x){return clamp(x,0.,1.);}
float disc(float x,float r,float feather){return 1.-smoothstep(r-feather,r+feather,x);}
float ao(vec3 d,float s){return exp(-dot(d,d)/(s*s));}
float hash(vec3 p){
    p=fract(p*vec3(.1031,.103,.0973));
    p+=dot(p,p.yzx+33.33);
    return fract((p.x+p.y)*p.z);
}
float noise(vec3 q){
    vec3 a=floor(q),f=fract(q);f=f*f*(3.-2.*f);
    vec3 x=vec3(1,0,0),y=x.yxz,z=x.yzx;
    return mix(mix(mix(hash(a),hash(a+x),f.x),mix(hash(a+y),hash(a+x+y),f.x),f.y),
          mix(mix(hash(a+z),hash(a+x+z),f.x),mix(hash(a+y+z),hash(a+x+y+z),f.x),f.y),f.z);
}
vec3 light(vec3 base,vec3 n,float gloss){
    float sun=smoothstep(-.83,1.17,dot(n,L));
    float edge=pow(1.-sat(dot(n,V)),3.);
    float floorLight=smoothstep(.14,.92,n.y);
    vec3 radiance=mix(vec3(.632,.657,.706),vec3(1.051,1.047,1.039),sun);
    radiance+=floorLight*vec3(.113,.087,.064);
    radiance+=edge*vec3(.097,.101,.106);
    float fill=pow(sat(dot(n,normalize(vec3(-.86,-.5,-.38)))),3.4);
    radiance+=fill*vec3(.142,.147,.166);
    vec3 h=normalize(V+L);
    vec3 col=base*radiance+vec3(.034*pow(sat(dot(n,h)),9.)+gloss*pow(sat(dot(n,h)),38.));
    return min(vec3(.929),col)+.071*(1.-exp(-max(vec3(0.),col-.929)/.071));
}
vec3 eyeball(vec3 n){
    vec3 q=normalize(Q);
    vec2 center=vec2(-uArg*.084,-.082)+uState[0].xy*vec2(.302,.246);
    vec3 gaze=normalize(vec3(center,sqrt(1.-dot(center,center))));
    vec2 uv=q.xy-center;
    float r=length(cross(q,gaze));
    float angle=atan(uv.y,uv.x);
    float radius=.494+.021*uState[0].w-.021*uMood[0].z;
    vec3 sclera=light(vec3(.967,.968,.99),n,.012);
    float band=.09*sin(angle*57.+2.5*sin(angle*13.)+r*18.)+.055*sin(angle*110.-r*13.);
    float lum=.41+uv.y*.94+band+.17*sin(r*29.);
    vec3 iris=mix(vec3(.02,.095,.252),vec3(.115,.679,1.),sat(lum));
    iris*=.37+.63*disc(r,radius*.916,.041);
    iris=mix(iris,vec3(.013,.021,.058),disc(r,radius*.626,.025));
    vec3 eye=mix(sclera,iris,disc(r,radius,.023)*step(0.,dot(q,gaze)));
    float seam=abs(q.y+.102*q.x*uArg+.16);
    eye*=1.-.24*smoothstep(.39,.94,seam);
    eye*=.83+.17*smoothstep(.03,.63,q.z);
    eye+=vec3(.025,.065,.142)*exp(-sq((uv.y+.26)/.15));
    vec3 refl=reflect(-V,n);
    eye+=vec3(.18,.215,.23)*pow(sat(dot(refl,normalize(vec3(.7,-.66,.23)))),8.);
    eye+=vec3(1.06)*disc(length(uv-vec2(.165,-.24)),.135,.03);
    eye+=vec3(.83)*disc(length(uv-vec2(.284,-.094)),.054,.021);
    eye+=vec3(.72)*disc(length(uv-vec2(-.234,.157)),.038,.018);
    return eye;
}
void main(){
    vec3 n=normalize(N);
    int m=uMaterial;
    if(m==3) {
        vec2 v=U*2.-1.;
        float a=uArg*pow(sat(1.-dot(v,v)),2.35);
        dst=vec4(C*a,a);
        return;
    }
    if(m==2||m==17){dst=vec4(C,1.);return;}
    vec3 base=C;
    float occ=1.;
    vec3 add=vec3(0.);
    float gloss=.008;
    float satin=0.;
    vec3 grain=Q;
    if(m==6){
        float y=(Q.y-19.25+7.5*sq(Q.x/43.8))/24.5;
        float x=Q.x/(47.6*(1.-.117*y));
        if(Q.z>0. && pow(abs(x),2.817)+pow(abs(y),2.691)<1.) discard;
        vec3 side=vec3(abs(Q.x),Q.yz);
        occ-=.52*ao(side-vec3(38.,-18.,42.),14.);
        occ-=.13*ao(side-vec3(25.,-60.,-4.),22.);
        occ-=.09*ao(side-vec3(6.,45.,43.),24.);
        occ-=.138*ao(vec3(Q.x,Q.y-63.,Q.z-24.),24.);
        occ-=.14*ao(side-vec3(45.,80.,7.),19.);
        occ-=.18*ao(side-vec3(47.,100.,16.),19.);
        occ-=.16*smoothstep(108.,145.,Q.y);
        base=mix(base,vec3(1.,.793,.734),.123*ao(side-vec3(40.,-8.,37.),14.));
        float belly=length(vec2(Q.x/(31.+.062*(Q.y-113.)),(Q.y-112.)/38.5));
        float pad=disc(belly,1.,.035)*smoothstep(-3.,12.,Q.z);
        base=mix(base,mix(vec3(1.,.833,.751),vec3(.962,.682,.591),smoothstep(83.,157.,Q.y)),pad);
        n=normalize(n+vec3(Q.x*.0068,(Q.y-110.)*.005,0.)*pad);
        occ-=.035*exp(-sq((belly-1.04)/.057))*pad;
        satin=1.-pad*.72;
    }
    if(m==7){
        base=mix(vec3(.855,.476,.434),peach,smoothstep(.02,.38,U.y));
        base=mix(base,vec3(.964,.906,.864),smoothstep(.87,1.,U.y)*.45);
        occ*=.78+.22*smoothstep(0.,.18,U.y);
        occ-=.52*ao(vec3(abs(Q.x),Q.yz)-vec3(38.,-17.,42.),15.8);
        gloss=.015;
    }
    if(m==8){
        vec3 cavity=mix(vec3(.074,.016,.029),vec3(.31,.048,.069),smoothstep(-3.,40.,Q.y));
        cavity+=vec3(.094,.036,.036)*exp(-U.y*26.);
        cavity*=1.-.28*ao(vec3(abs(Q.x),Q.y,Q.z)-vec3(18.,8.,38.),14.);
        dst=vec4(cavity,1.);return;
    }
    if(m==9){
        occ=.49+.56*smoothstep(-2.,12.,Q.y);
        occ-=.11*sat(-Q.x*.043);
        gloss=.039;
    }
    if(m==10){
        base*=.84+.16*smoothstep(-8.,0.,Q.y);
        occ-=.19*exp(-sq(Q.x/3.1))*smoothstep(0.,8.,-Q.y);
        occ*=.51+.49*smoothstep(-2.,11.,Q.z);
        gloss=.1;
    }
    if(m==11){
        float k=(Q.y+38.)/51.;
        float r=length(vec2((Q.x-1.45*sin(k*3.))/(20.1-7.3*k),k+.025));
        float d=disc(r,.765,.026)*disc(-cos(U.x*TAU),-.03,.035);
        base=mix(base,mix(vec3(1.,.817,.745),vec3(.957,.682,.612),smoothstep(-.65,.88,-k)),d);
        occ*=1.-.117*d*smoothstep(.35,.81,r)-.185*smoothstep(-16.,16.,Q.y);
        satin=1.-.67*d;
    }
    if(m==13){dst=vec4(eyeball(n),1.);return;}
    if(m==18||m==19){
        base=mix(vec3(.954,.654,.58),vec3(1.,.804,.728),smoothstep(.0,.07,U.y));
        occ-=.14*(1.-smoothstep(.0,.02,U.y))+.21*smoothstep(.26,.87,U.y);
        gloss=.023;
    }
    if(m==14) {
        float t=Q.z, side=uArg;
        float wave=uLimb[1].w;
        float e=exp(-sq((t-.319)/.041));
        float inside=sat(dot(n,normalize(vec3(-side,.17,.42))));
        occ-=.074*e*inside;
        occ-=.15*(1.-smoothstep(.0,.25,t));
        occ-=.036*exp(-sq((t-.685)/.085));
        occ-=.11*sat(n.y)*smoothstep(.32,.59,t);
        if(t<.26) {
            vec3 joinNormal=normalize(vec3(side*.71,-.21,.68));
            n=normalize(mix(joinNormal,n,smoothstep(.02,.245,t)));
        }
        vec2 st=vec2(Q.x/.685,(t-.849)/.101);
        float pad=disc(length(st),1.,.06)*smoothstep(.28,.88,Q.y);
        base=mix(base,peach,pad);
        occ-=.23*ao(vec3(Q.x*uArg+1.,Q.y+.08,(t-.849)*10.),.55)*smoothstep(.66,.78,t);
        occ-=.15*sat(Q.y)*smoothstep(.69,.84,t)*uLimb[2].w;
        occ-=.067*smoothstep(303.,354.,P.y);
        grain=vec3(Q.xy*19.,Q.z*177.);
        satin=1.-pad*.85;
    }
    if(m==15) {
        base=mix(base,peach,smoothstep(-.2,9.,Q.y)*.74);
        occ-=.14*(1.-smoothstep(-11.,8.,Q.z));
        satin=.77;
    }
    if(m==4){
        base=mix(base,vec3(1.,.39,.102),uArg);
        add+=uArg*vec3(.28,.13,.035);
    }
    if(m==1)gloss=.19;
    if(satin>0.){
        // Bind-space nap and broad variations stay attached to the surface.
        float fine=noise(grain*vec3(1.12,.74,1.05))-.5;
        float soft=noise(grain*.175)-.5;
        n=normalize(n+vec3(.025*fine,-.027*fine,.014*soft)*satin);
        occ+=satin*(.036*fine+.012*soft);
        add+=satin*.054*vec3(1.,.98,.954)*pow(1.-sat(dot(n,V)),2.);
    }
    vec3 c=light(base,n,gloss)*occ+add;
    dst=vec4(c,1.);
}
