-- writes what a server knows of every surface to data/surfaces.txt, for Assets/lua/surfaces.txt
local FIELDS = { "name", "material", "hardnessFactor", "hardThreshold", "hardVelocityThreshold", "reflectivity", "roughnessFactor", "roughThreshold", "jumpFactor", "maxSpeedFactor", "climbable", "density", "dampening", "elasticity", "friction", "thickness", "breakSound", "bulletImpactSound", "impactHardSound", "impactSoftSound", "rollingSound", "scrapeRoughSound", "scrapeSmoothSound", "stepLeftSound", "stepRightSound", "strainSound" }
local lines = { table.concat( FIELDS, " " ) }

for i = 0, 1000 do
	local surface = util.GetSurfaceData( i )
	if ( !surface ) then break end

	local values = {}

	for _, field in ipairs( FIELDS ) do
		local value = surface[ field ]
		values[ #values + 1 ] = isnumber( value ) and string.format( "%g", value ) or ( value == "" and "-" or value )
	end

	lines[ #lines + 1 ] = table.concat( values, " " )
end

file.Write( "surfaces.txt", table.concat( lines, "\n" ) )
