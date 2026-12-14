using System.Numerics;
using LibreLancer.Data.Ini;

namespace LibreLancer.Data.Schema.Constants;

[ParsedSection]
public partial class PhySysConsts
{
    [Entry("MATERIAL_FRICTION")]
    public float MaterialFriction = 0.1f;
    [Entry("MATERIAL_ELASTICITY")]
    public float MaterialElasticity = 0.9f;
    [Entry("DEFAULT_LINEAR_DAMPING")]
    public float DefaultLinearDamping = 0.5f;
    [Entry("DEFAULT_ANGULAR_DAMPING")]
    public Vector3 DefaultAngularDamping = new(0.2f, 0.2f, 0.2f);
    // Other internal PhySysConsts from Freelancer are not applicable to
    // the LibreLancer physics engine, and so are not parsed on purpose.
}
