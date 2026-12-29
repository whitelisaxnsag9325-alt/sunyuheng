#version 330 core
in vec3 P,N,C,Q;
in vec2 U;
in vec2 joinShade;
out vec4 dst;
uniform mat4 uState,uMood,uArms[2];
uniform int uMaterial;
uniform float uArg;
const float TAU=6.283185307;
const vec3 V=vec3(0.,0.,1.);
const vec3 L=vec3(.611,-.607,.509);
const vec3 peach=vec3(.975,.796,.747);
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
    vec3 radiance=mix(vec3(.65,.633,.634),vec3(1.004,.996,.982),sun);
    radiance+=floorLight*vec3(.109,.094,.079);
    radiance+=edge*vec3(.069,.08,.092);
    float fill=pow(sat(dot(n,normalize(vec3(-.86,-.5,-.38)))),3.4);
    radiance+=fill*vec3(.112,.127,.154);
    vec3 h=normalize(V+L);
    vec3 col=base*radiance+vec3(.034*pow(sat(dot(n,h)),9.)+gloss*pow(sat(dot(n,h)),38.));
    return min(vec3(.929),col)+.071*(1.-exp(-max(vec3(0.),col-.929)/.071));
}
vec3 eyeball(vec3 n){
    vec3 q=normalize(Q);
    // Converge on a nearby key, then softly limit travel at the eyelids.
    float blink=uMood[1][uArg<0.?0:1];
    vec2 center=(uArg<0.?vec2(.058,-.079):vec2(-.063,-.069));
    vec2 look=uState[0].xy*vec2(.369,.298);
    look=mix(look,vec2(-.034*uArg,.09),smoothstep(.18,.98,blink));
    center+=look*inversesqrt(1.+1.75*dot(look,look));
    vec3 gaze=normalize(vec3(center,sqrt(1.-dot(center,center))));
    vec2 uv=q.xy-center;
    float r=length(cross(q,gaze));
    float angle=atan(uv.y,uv.x);
    float radius=(uArg<0.?.533:.538)+.026*uState[0].w-.017*uMood[0].z;
    vec3 sclera=light(vec3(.967,.968,.99),n,.012);
    float band=.09*sin(angle*57.+2.5*sin(angle*13.)+r*18.)+.055*sin(angle*110.-r*13.);
    float lum=.41+uv.y*.94+band+.17*sin(r*29.);
    vec3 iris=mix(vec3(.037,.167,.328),vec3(.199,.556,.837),sat(lum));
    iris*=.37+.63*disc(r,radius*.916,.041);
    iris=mix(iris,vec3(.022,.036,.083),disc(r,radius*.642,.025));
    vec3 eye=mix(sclera,iris,disc(r,radius,.023)*step(0.,dot(q,gaze)));
    float seam=abs(q.y+.102*q.x*uArg+.16);
    eye*=1.-.24*smoothstep(.39,.94,seam);
    eye*=.83+.17*smoothstep(.03,.63,q.z);
    eye+=vec3(.025,.065,.142)*exp(-sq((uv.y+.26)/.15));
    vec3 refl=reflect(-V,n);
    eye+=vec3(.18,.215,.23)*pow(sat(dot(refl,normalize(vec3(.7,-.66,.23)))),8.);
    // Reflection follows the window light in camera space, not the pupil.
    vec2 lens=n.xy-look*.19;
    float sparkle=disc(length(lens-vec2(.152,-.221)),.137,.034)
                 +.76*disc(length(lens-vec2(.312,-.099)),.056,.028);
    eye+=vec3(.56*disc(length(uv-vec2(.123,-.205)),.083,.025)*sat(n.z*2.));
    eye+=vec3(sparkle+.19*exp(-sq(length(lens-vec2(-.18,.26))/.105)));
    return eye;
}
void main(){
    vec3 n=normalize(N);
    int m=uMaterial;
    if(m==3||m==22) {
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
        float q=Q.x/41.3;
        float y=(Q.y-14.12+3.85*q*q)/(21.6+3.85*q*q);
        float x=Q.x/(44.4*(1.-.137*y));
        // As the jaw closes the cheek takes over the outer mouth.
        // Keep the cut beneath the overlapping rim at every weight.
        float seal=smoothstep(.20,1.,uArg);
        vec2 cut=vec2(x,y-.04*seal)/(vec2(1.)-vec2(.25,.86)*seal);
        if(Q.z>0. && pow(abs(cut.x),3.10)+pow(abs(cut.y),2.99)<1.) discard;
        vec3 side=vec3(abs(Q.x),Q.yz);
        occ-=.36*ao(side-vec3(37.,-26.,47.),15.);
        occ-=.21*ao(side-vec3(54.,-7.,-2.),30.);
        occ-=.14*ao(side-vec3(6.,-73.,3.),21.);
        occ-=.13*ao(side-vec3(25.,-64.,-4.),22.);
        occ-=.09*ao(side-vec3(6.,45.,43.),24.);
        occ-=.105*ao(vec3(Q.x,Q.y-60.,Q.z-30.),29.);
        occ-=.082*ao(side-vec3(45.,80.,7.),19.);
        occ-=.091*ao(side-vec3(47.,100.,16.),19.);
        occ-=.135*smoothstep(118.,182.,Q.y);
        occ-=.23*smoothstep(102.,134.,Q.y)*smoothstep(-15.,33.,Q.z);
        occ-=.054*ao(side-vec3(1.,64.,43.),24.);
        occ-=.15*ao(side-vec3(36.,-17.,47.),14.);
        occ-=.17*ao(side-vec3(34.,-34.,43.),12.);
        occ-=.26*ao(Q-vec3(0.,151.,-54.),22.);
        occ-=.16*ao(side-vec3(12.,165.,-6.),21.);
        base=mix(base,vec3(1.,.793,.734),.2*ao(side-vec3(40.,-8.,37.),14.));
        float belly=length(vec2(Q.x/(26.+.044*(Q.y-121.)),(Q.y-121.)/38.));
        float pad=disc(belly,1.,.035)*smoothstep(3.,18.,Q.z);
        base=mix(base,mix(vec3(.997,.837,.796),vec3(.945,.72,.69),smoothstep(83.,157.,Q.y)),pad);
        n=normalize(n+vec3(Q.x*.0031,(Q.y-110.)*.0026,0.)*pad);
        occ-=.035*exp(-sq((belly-1.04)/.057))*pad;
        satin=1.-pad*.72;
    }
    if(m==7){
        satin=uArg*smoothstep(.05,.4,U.y);
        base=mix(vec3(.89,.555,.501),peach,smoothstep(.02,.38,U.y));
        base=mix(base,vec3(1.,.985,.963),uArg*smoothstep(.02,.32,U.y));
        float cheek=smoothstep(32.,44.,abs(Q.x));
        base=mix(base,vec3(1.,.985,.963),smoothstep(.87-.36*cheek,1.,U.y)*(.53+.47*cheek));
        occ*=.78+.22*smoothstep(0.,.18,U.y);
        occ-=.46*ao(vec3(abs(Q.x),Q.yz)-vec3(37.,-26.,51.),15.8);
        occ-=.062*cheek;
        gloss=.015;
    }
    if(m==8){
        vec3 cavity=mix(vec3(.103,.027,.024),vec3(.272,.068,.071),smoothstep(-3.,40.,Q.y));
        cavity+=vec3(.094,.036,.036)*exp(-U.y*26.);
        cavity*=1.-.28*ao(vec3(abs(Q.x),Q.y,Q.z)-vec3(18.,8.,38.),14.);
        dst=vec4(cavity,1.);return;
    }
    if(m==9){
        occ=.55+.52*smoothstep(-3.,10.,Q.y);
        occ-=.11*sat(-Q.x*.043);
        gloss=.039;
    }
    if(m==10){
        base*=.67+.11*smoothstep(-8.,0.,Q.y);
        occ-=.19*exp(-sq(Q.x/3.1))*smoothstep(0.,8.,-Q.y);
        occ*=.6+.4*smoothstep(-2.,10.,Q.z);
        gloss=.1;
    }
    if(m==11){
        float k=(Q.y+45.)/58.;
        float r=length(vec2(Q.x/(23.9-7.5*k),k+.052));
        float d=disc(r,.769,.022)*disc(-cos(U.x*TAU),-.03,.035);
        base=mix(base,mix(vec3(1.,.863,.801),vec3(.966,.74,.708),smoothstep(-.65,.88,-k)),d);
        occ*=1.-.066*d*smoothstep(.35,.81,r)-.115*smoothstep(-39.,6.,Q.y);
        occ-=.109*ao(Q-vec3(0.,-33.,4.),23.);
        satin=1.-.67*d;
    }
    if(m==12){
        float sole=smoothstep(174.,184.,Q.y);
        occ-=.066+.18*sole+.155*ao(Q-vec3(23.,161.,22.),18.);
        occ-=.22*smoothstep(-8.,34.,Q.z)*(1.-.38*smoothstep(153.,181.,Q.y));
        occ-=.057*ao(Q-vec3(39.,144.,28.),14.);
        vec2 local=Q.xy-vec2(45.25,159.8);
        float oval=length(vec2((local.x-.13*local.y)/12.45,(local.y+.114*local.x)/15.35));
        float front=smoothstep(41.,48.,Q.z+.235*local.x);
        float pad=disc(oval,1.,.053)*front;
        base=mix(base,vec3(.989,.748,.714),pad);
        occ-=.06*exp(-sq((oval-1.)/.072))*front;
        satin=.92-.57*pad;
    }
    if(m==16){
        occ-=.16*smoothstep(-5.,12.,Q.z);
        satin=1.;
    }
    if(m==13){dst=vec4(eyeball(n),1.);return;}
    if(m==18||m==19){
        base=mix(vec3(.935,.678,.65),vec3(.995,.812,.771),smoothstep(.0,.07,U.y));
        occ-=.14*(1.-smoothstep(.0,.02,U.y))+.21*smoothstep(.26,.87,U.y);
        gloss=.023;
    }
    if(m==14) {
        float t=Q.z, touch=uArms[uArg>0.?0:1][2].w;
        occ-=.08*sat(n.y)*smoothstep(.24,.6,t);
        float along=t<.845?(t-.845)/.155:sin((t-.845)*TAU/.62);
        vec2 st=vec2(Q.x/.72,(along-.12)/.71);
        float pad=disc(length(st),1.,.055)*smoothstep(.25,.88,Q.y)*(1.-touch);
        float shape=uArms[uArg>0.?0:1][1].w;
        float thumb=shape*smoothstep(.2,.49,Q.y)*smoothstep(.35,.69,-uArg*Q.x)
                   *smoothstep(-.25,.14,along)*(1.-smoothstep(.3,.63,along));
        base=mix(base,peach,max(pad,.83*thumb));
        occ-=.078*shape*ao(vec3(Q.x*uArg+.79,Q.y-.19,(along-.61)*.72),.25);
        occ-=.09*sat(Q.y)*smoothstep(.69,.84,t)*touch;
        occ-=.165*smoothstep(291.,308.,P.y);
        grain=vec3(Q.xy*19.,Q.z*177.);
        satin=1.-pad*.85;
    }
    if(m==4||m==5){
        float press=m==5?U.x:uArg;
        base=mix(base,vec3(1.,.365,.233),press);
        add+=press*vec3(.28,.13,.04);
    }
    if(m==1||m==4)
        occ-=.23*uMood[3].z*ao((Q-vec3(0.,0.,-10.))*vec3(1.,1.7,.8),21.);
    if(m==1)gloss=.14;
    if(m==21){
        // Penumbra of the floating desk, plus a broad shadow beneath the haunch.
        occ-=.062+.089*smoothstep(-17.,84.,P.z)+.17*ao(P-vec3(0.,405.,-8.),94.);
        occ-=.072*sat(.4-P.x/170.);
    }
    if(m==20){
        gloss=.078;
        float side=abs(Q.x);
        occ-=.14*ao(vec3(side-53.,Q.y+7.,Q.z+2.),27.);
        occ-=.082*ao(vec3(side-62.,Q.y+30.,Q.z),14.);
    }
    if(satin>0.){
        // Bind-space nap and broad variations stay attached to the surface.
        float fine=noise(grain*vec3(1.12,.74,1.05))-.5;
        float soft=noise(grain*.175)-.5;
        n=normalize(n+vec3(.025*fine,-.027*fine,.014*soft)*satin);
        occ+=satin*(.021*fine+.012*soft);
        add+=satin*.034*vec3(1.,.98,.954)*pow(1.-sat(dot(n,V)),2.);
    }
    if(m==6 && Q.y<125.)base=mix(base,C,joinShade.x);
    occ=mix(occ,joinShade.y,joinShade.x);
    vec3 c=light(base,n,gloss)*occ+add;
    dst=vec4(c,1.);
}
