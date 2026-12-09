// Colours given as sRGB numbers — a particle style's, the stages', the palette's: what their chips and
// bars in the windows show — as the light they stand for, in a picture kept in linear light. (In a
// project whose pictures are kept in sRGB numbers, they are used as they are.)
#ifndef ROOTVIEW_COLOURS_INCLUDED
#define ROOTVIEW_COLOURS_INCLUDED

float3 RVFromSRGB(float3 c)
{
#if defined(UNITY_COLORSPACE_GAMMA)
    return c;
#else
    return lerp(pow(max((c + 0.055) / 1.055, 0.0), 2.4), c / 12.92, step(c, 0.04045));
#endif
}

#endif
